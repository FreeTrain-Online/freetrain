# Writing FreeTrain Online plugins

> **Status: design target, 19 December 2026.** This page describes how plugin
> loading is meant to work. It does not yet match the code exactly.
> [Today and the gap](#today-and-the-gap) lists the differences. The ExAV parity
> rules still apply: bundled plugins stay faithful to ExAV 2.1.1.12.

## In short

- A plugin is a directory with one `plugin.xml` and the PNG, WAV and Opus
  files the manifest names.
- XML is the only format you write. You never write, generate or commit JSON.
- When the game server starts, it reads your XML, checks it and builds an
  internal **prepared pack**, which it serves to browsers. The prepared pack
  is temporary. It lives in memory or in a cache, and the server rebuilds it
  when your files change. Nobody edits it, and it is not a public format.
- Plugins contain no code. Each contribution `type` selects behaviour that is
  built into the game. Existing types cover buildings, stations, rail
  accessories, trains, land covers, roads, sounds and more. A new kind of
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
  loaded exactly like an external set passed with `--plugin-dir`. There is no
  second pipeline and no committed catalog.
- **The content key** is a hash of every source byte in the set plus the
  loader version. If either changes, the server builds a new key. The key
  keeps server and browser in step and names the cache entry. Saves refer to
  the set ID, the set version and contribution IDs. They do not refer to a
  hash of the generated catalog.
- **Provenance is separate.** Archive pins, source hashes and review records
  are audit data. They are not part of the prepared pack that the game reads.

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
      <button>Townhouse credits</button>
      <title>Townhouse plugin set</title>
      <text>Buildings drawn by …</text>
    </locale>
    <locale lang="ja">
      <button>タウンハウスのクレジット</button>
      <title>タウンハウスプラグインセット</title>
      <text>…</text>
    </locale>
  </credits>
  <notice path="NOTICE.txt" />
</plugin-set>
```

- The set ID matches `[a-z0-9][a-z0-9._-]{0,95}`.
- Raise `version` whenever you publish a change.
- Each set gets its own credits button in the game. Credits are plain text.
  Rich text, HTML and scripts are never rendered.
- Every set must name at least one notice: a licence or readme file shipped
  with it.

## Plugin directories

- **The directory name is the plugin ID.** Plugin IDs must be unique across
  every set the server loads. Use reverse-domain names such as
  `com.example.townhouses`. Older IDs like `SpeedLimit` still load.
- **Never rename a published plugin or contribution ID.** Saves and other
  plugins refer to these IDs.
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
  <title>Half-voxel Houses</title>
  <author>C477@2-ryome</author>
  <homepage>http://www.rocket.ne.jp/~nao/</homepage>
  <depend on="jp.co.tripod.chiname.lib.halfvoxel" />

  <contribution type="picture" id="{170B8A99-4A14-42EE-C477-AA5C3FB3F387}">
    <picture src="oldhouses_hv.png" />
  </contribution>

  <contribution type="HalfVoxelStructure" id="{A5AD425E-BE10-4470-C477-204D881878E5}-0">
    <group>Half-voxel buildings</group>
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
      <text field="title" source="Half-voxel Houses">半ボクセル住宅</text>
      <text field="author" source="C477@2-ryome">C477@2両目</text>
      <text contribution="{A5AD425E-BE10-4470-C477-204D881878E5}-0"
            field="name" source="Two-story gabled house A">切妻二階建てA</text>
    </locale>
  </localizations>
</plug-in>
```

### File rules

- UTF-8, declared as `encoding="utf-8"`.
- No `<!DOCTYPE>`, no entities and no XInclude. If several contributions share
  a block, such as `<population>`, write it out in each one.
- The root element is `<plug-in>`. One ExAV library uses `<plugin>`, which is
  also accepted.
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
| `<description>` | trains and others | Longer text. Can be localized. |
| `<price>` | buildable things | Integer, in yen. |
| `<category byid="…"/>` | the 12 catalog types below | Building catalog placement. At least one is required. |
| `<sprite>`, `<picture ref>` | everything drawn | Image and the crop rectangles in it. |
| `<population>` | buildings | Residents or visitors. `<class name>` selects a built-in model. |

### Categories

Contributions of the types `commercial`, `varHeightBuilding`,
`HalfVoxelStructure`, `station`, `railStationary`, `railSignal`,
`electricPole`, `specialRail`, `road`, `DummyCar`, `land` and
`specialStructure` need one or more `<category byid="…"/>` elements. They
must be direct children of the contribution. The IDs come from the game's
category tree, which is ExAV's `CategoryTree.xml`. Use `00` for "none".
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
  - `field` is `title` or `author` at plugin level. With
    `contribution="{id}"` it can also be `name`, `group`, `subgroup`,
    `description` or `author`.
  - `source` repeats the current English text. If you change the English text
    and forget the translation, loading fails. That catches stale translations.
- A missing translation falls back to English.
- Every player-visible string belongs in the manifest. Don't put translations
  in game code.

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
- `bgm`: `<href>tune.mid</href>`. Browsers do not play MIDI. Ship an Opus
  recording with the same base name (`tune.opus`). The MIDI file stays as the
  source.

### Contribution types

The `type` attribute selects a built-in handler. Some handlers also read a
`<class name="…"/>` child. That name only **selects** built-in behaviour: no
code is loaded and `codebase` is ignored.

| Type | Adds | Notes |
| --- | --- | --- |
| `picture` | Image sheet | See [Pictures](#pictures). |
| `commercial` | Fixed-size building | `<size>`, `<height>`, 3D `<sprite>`. |
| `varHeightBuilding` | Building with stacked floors | `<pictures>` with `<top>` and `<bottom>`, `<minHeight>`/`<maxHeight>`. |
| `HalfVoxelStructure` | Half-voxel building | Needs `jp.co.tripod.chiname.lib.halfvoxel`. |
| `station` | Station building | Same sprite model as `commercial`. |
| `railStationary` | Rail accessory or pier | Same sprite model as `commercial`. |
| `railSignal` | Signal | `<side>` left or right. |
| `electricPole` | Overhead-line pole | |
| `specialRail` | Bridge, tunnel or girder rail | |
| `road` | Road style | |
| `DummyCar` | Road traffic sprite | Colour variants via `colorMapped`. |
| `land` | Ground cover, fence, forest, field | `<class name>` selects the builder: `StaticLandBuilder`, `RandomLandBuilder`, `FenceBuilder`, `ForestBuilder`, `RiceFieldBuilder`, `XVinylHouseBuilder`/`YVinylHouseBuilder`, `CreekBuilder` or `Bulldozer`. |
| `trainCar` | Rolling-stock car | `<class name>` is `SymTrainCarImpl`, `AsymTrainCarImpl` or `ReverseTrainCarImpl`. Capacity, seats. |
| `train` | Train formation for sale | `<composition>`, `<price>`, `<speed>`, `<fare>`, `<amenity>`. |
| `colorMapTrainPicture` | Train livery template | |
| `trainDepartureBell` | Departure bell | WAV. |
| `bgm` | Background music | MIDI plus Opus. |
| `specialStructure` | Terrace and similar | Built-in only for now. |

These types belong to the core plugins. A third-party set that declares one
fails validation, unless the declaration matches a built-in binding exactly:
`contribution` (factory), `menu`, `dockingContent`, `newGame`,
`trainController`, `accountGenre`, `spriteFactory`, `spriteLoader`,
`ColorLibrary` and `anonymous`.

ExAV families that have no handler yet fail validation with a clear message.
These include `GenericStructure` and road accessories. See
[the full-suite boundary](web-parity-plugin-startup.md#full-suite-conversion-boundary).

## Checking your plugin

Proposed workflow:

```sh
# Validate a set without starting a game; same loader as the server.
freetrain-plugins check /path/to/my-plugin-set

# Run a local server with the set enabled.
dotnet run --project src/FreeTrain.Online.Server -- --plugin-dir /path/to/my-plugin-set
```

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
- a missing notice or bad credits in `plugin-set.xml`.

A crop rectangle that reaches outside its sheet is a warning, not an error.
The affected frame is not drawn. The bundled ExAV content has 18 such crops,
which are kept for parity, so fix any that `check` reports in new art.

A future `--gallery` option should write every sprite of the set to contact
sheets, so you can review the art without placing it in a world.

## Content guidelines

- Don't use real company names, logos or trademarks in names, art or credits.
  Invent names.
- If your plugin continues an ExAV-era idea, credit the original author in
  `<author>` in the derived-set style, for example
  `FreeTrain Online contributors←C477@2両目`. Add a comment that says what is
  new.
- Changing a published contribution's price, size or capacity changes worlds
  that already use it. Prefer adding a new contribution and raise the set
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
| DTD and entities | Internal `<!DOCTYPE>` entities share blocks, such as `&housePopulation3;`. | Not allowed. Blocks are written out in full. Historical optional sets may still use bounded internal entities and `xml-include` entries declared in `plugin-set.xml`. |
| Source language | Japanese text in the elements. | English text in the elements. Japanese goes in `<localizations>`, and each translation is tied to its English `source`. |
| Author names | Japanese handles. | Romanized in the English source, such as `C477@2-ryome`. The original goes in the `ja` locale. |
| Images | BMP (4, 8 or 24 bit). `src="x.bmp"`. | PNG 8-bit RGB. `src="x.png"`. Pixels, the colour key and the night markers are identical, because the conversion is lossless. |
| Code | `<class name codebase>`, `<implementation>` and factory contributions (`type="contribution"`) load .NET DLLs. C# sources sit beside the manifest. | Nothing is loaded. Type and class names only select built-in handlers. An unknown selector is an error. The C# sources were removed, and some `.resx` files stay as inert resources. |
| Categories | `<category byid\|byname [hide]>` inside the `<structure>` of `GenericStructure` contributions, read by `lib.generic`. `byid` is hexadecimal. An unknown ID falls back to the root. | A direct child of the contribution, `byid` only (plus `hide`). Required on 12 types. An unknown ID is an error. `lib.generic` is retired, and its `CategoryTree.xml` is kept as the category list. |
| Validation | Lenient. Many problems fall back to defaults. | Strict. Duplicate IDs, missing or cyclic dependencies, ambiguous case-insensitive paths, path escapes and stale translations fail loading. |
| Music | MIDI, played by the desktop player. | MIDI is kept as the source. The browser plays an Opus recording with the same base name. |
| Bells | WAV. | Unchanged. |
| Picture semantics | Seasons inherit spring. Only the first child override can be the night image. | Unchanged, including the first-child quirk. |
| Auxiliary data | The stock market's `companies.xml`, `events.xml` and `typelist.xml` are Shift_JIS. | Unchanged so far. Target: UTF-8, see below. |
| Original plugins | None. | Port-authored plugins such as `online.freetrain.road.cars` use the same format and credit their ExAV heritage. |

## Today and the gap

This is how the code works on 19 December 2026 (commit `e970aa8c`), and what
has to change to reach the design above.

**Where declarations come from.** `scripts/prepare-bundled-content.py` builds
the bundled catalog, but the declaration trees in it come from
`content/bundled-v2/review.json`: the pinned ExAV declarations, in Japanese.
Only three things are taken from `plugins/*/plugin.xml`:

- `<category>` elements, overlaid on the pinned trees;
- English text, taken from the `source` attributes of `<localizations>`;
- the presence of the PNG files.

Changing a price, size or sprite in `plugin.xml` currently has **no effect**,
and no check reports the drift. The exception is the port-original
`online.freetrain.road.cars`, which is read directly, and only for the types
`picture` and `DummyCar`. **Target:** `plugin.xml` is the only source.
`review.json` becomes audit evidence that a parity check compares against, not
a build input.

**The intermediate format is committed.** Preparation writes about 9 MB of
`catalog.json` twice (`src/FreeTrain.Online.Content/bundled-v2.json` and
`web/public/content/bundled-v2/catalog.json`), plus per-plugin
`metadata.json`, `provenance.json` and the derived day/night PNGs. All of them
are committed and hash-pinned. `deno task --cwd web generate:contracts` then
derives more committed JSON (`web/src/generated/*.json`). **Target:** none of
this is committed. The server builds it at startup, or the build step does,
into a cache keyed by the content key.

**Two pipelines.** Bundled content is prepared offline and committed. Optional
sets (`--plugin-dir`, `plugin-set.xml`) are prepared at server startup by
running the same Python code, which is why the server image ships Python 3.
**Target:** one loader in the server, the bundled plugins treated as a set, and
no Python at runtime.

**Raw declaration trees.** The catalog carries each contribution's XML as a
generic `{tag, attributes, text, children}` tree. Consumers then search it
by hand: `web/scripts/generate-contracts.mjs`, and `CityProfiles.cs` with
`RailwayProfiles.cs` in `src/FreeTrain.Online.Content/`. **Target:** the
prepared pack holds typed, validated records per contribution type. Field
rules then live in one place, the loader.

**Hard-coded content knowledge.** Several lists in code duplicate what
manifests should say:

- `ORIGINAL_PLUGINS` and `ORIGINAL_TYPES` in the preparation script;
- the set of 12 category types;
- specific contribution GUIDs in `generate-contracts.mjs`.

**Target:** the loader discovers plugins from the set, and gameplay binds by
type and handler.

**Translations outside XML.** 27 manifests still contain Japanese outside
`<localizations>`, much of it in player-visible fields. Examples: fence
names, the pier groups in
`stationary.ayase`, train descriptions and `system` entries. Some of their
English text lives in code instead, such as the pier-group table in
`generate-contracts.mjs`. **Target:** English source text plus
`<localizations>` everywhere, with no translation tables in code.

**Hash pins.** Saves, fixtures and profiles pin the SHA-256 of the whole
committed catalog. So any manifest change, even a title, forces a pin refresh;
retitling the car plugin took about 130 pin updates. **Target:** saves bind the set ID, the set version and
contribution IDs. The content key is used only for server/browser agreement
and caching. This belongs with the post-parity hash cleanup (POST-HASHES).

**Supporting files.**

- The category tree is read from
  `attic/plugins/jp.co.tripod.chiname.lib.generic/CategoryTree.xml`.
  **Target:** a core-owned file that ships with the game and is documented
  here.
- The stock-market data files are still Shift_JIS. **Target:** UTF-8.
- `doc/plugin.rnc` is a 34-line fragment, and its comments are garbled
  Shift_JIS. **Target:** a complete RELAX NG schema for `plugin.xml` and
  `plugin-set.xml` that editors can validate against, kept in sync with the
  loader by a test.

## Suggested order of work

1. Make `plugin.xml` the declaration source for bundled content. Add a parity
   check that compares the parsed manifests with `review.json`, so a deliberate
   manifest edit is visible and not silently ignored.
2. Move the remaining Japanese player-visible text into `<localizations>`, and
   delete the translation tables in code.
3. Replace raw declaration trees with typed records, and bind gameplay
   profiles by type and handler, not hard-coded GUIDs.
4. Port the loader to the server and run the bundled plugins through the
   optional-set path. Stop committing `catalog.json`, the metadata, provenance
   and derived PNGs, and the generated client JSON.
5. Rebind saves and fixtures to set ID, version and contribution IDs
   (POST-HASHES).
6. Publish the schema and the `check` command, and announce the format.

## Open questions

- **Loader language.** The server is .NET. The current converter is Python and
  the browser is TypeScript. This page assumes a C# loader in the server.
  Sharing one implementation with an offline tool is simplest in C#, but a
  TypeScript loader would let a static preview run without a server.
- **Shared blocks.** Without entities, repeated blocks such as `<population>`
  are copied into every contribution. Should the format add a small, explicit
  reuse mechanism, or is copying acceptable?
- **Reserved types.** Should third-party sets ever be allowed to add menus,
  train controllers or new-game presets, or do those stay core-only?
- **Hot reload.** Should a development server rebuild a set when its files
  change, and what happens to a running world that uses changed contributions?
