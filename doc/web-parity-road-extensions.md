# P7-24 road accessories and dummy cars

Stable ExAV 2.1.1.12 (`883cf7d`, `trunk/`) registers two road extensions in
`jp.co.tripod.chiname.lib`: road accessories and dummy cars. Each has a
contribution factory and a temporary Roads menu entry. The bundled plugins
declare **no** road accessory or dummy car. The browser therefore exposes both
catalogs as empty. It has no control to place, remove or select an item, and
it does not claim moving road traffic.

## Source declarations and dispositions

| Source declaration or API | Stable behavior | Browser disposition |
| --- | --- | --- |
| `roadAccessory` factory `{782BAFD9-2698-4C0E-C477-FFEA0F7D1B8A}` → `RoadAccessoryContribution` (`RoadAccessory.DLL`) | `FixedClassContributionFactory`. Instances would use the factory name as their type. | `CityProfile.RoadExtensions` and the generated `roadExtensions` client profile bind the registration with zero definitions. |
| `DummyCar` factory `{0A73F9C6-BDCC-43DF-C477-E28B76058E8C}` → `DummyCarContribution` (`DummyCars.DLL`) | Same factory pattern. | Same empty binding. |
| Accessory menu `{3773CA2C-11B5-4DCC-C477-2296E9EBEBA7}`, `アクセサリ(&A)...` | Adds an item to main-menu index 3, Roads. It opens the `道路アクセサリ` form over `listContributions(RoadAccessoryContribution)`. With an empty list, choosing **撤去** calls `onTypeChanged` with a null builder, which throws. | Road construction (`D`) has a **Road accessories and cars** disclosure. It reports **None installed** and has no remove control, so this source crash cannot be reached. |
| Car menu `{BFC035E9-8B0E-41D6-C477-72F99D820290}`, `自動車(&A)...` | Opens the `自動車` form. With an empty list, the form disables type, preview, color and placement. **撤去** stays enabled but does nothing. | The same disclosure reports **None installed**. It has no Remove control that does nothing. |
| `RoadAccessoryContribution` / `RoadAccessory` | Places an accessory on any `TrafficVoxel` that has a road. The north bit selects one of two orientations. It uses 2×2 crops of 32×32 at offset (0,16), drawn before and after the rail/car pass. It charges nothing and fills the shared accessory slot, replacing a pole or crossing. The remover clears any accessory on a road cell, and `onModified` then recreates an eligible `RRCrossing`. | No bundled instance. These rules are recorded for a future optional binding. That binding must decide whether to keep or adapt the replacement of crossings and poles. |
| `DummyCarContribution` / `DummyCar` | Stores a color-variation sprite pair and draws only after the rail/car pass. It is a stationary `TrafficVoxel.Accessory`, not `TrafficVoxel.car`. It neither occupies the cell for trains nor moves. It charges nothing. `ControllerForm.onTypeChanged` assigns `currentColor = colorVariations`, and `getSprites` wraps that out-of-range value to 0. | No bundled instance. These behaviors are recorded for the same future binding. |
| `TrafficVoxel.accessory` slot | One slot shared by `RRCrossing`, `ElectricPole`, `RoadAccessory` and `DummyCar`. | `TrafficComponents.Accessory` continues to accept only pole and crossing handlers. World construction, which save restore also uses, rejects road-extension menu or factory references. |
| `RoadDisambiguator` | Picks a road cell, or ground at or below the selected level. | No controller uses it. Road construction keeps its existing P7-21 picking. |
| `DummyCars/DummyCarController.cs` | Not among the DummyCars compile items. It is a stale copy of the signal-rail controller (`new SignalRailController()`, `SignalRailRoad`). | Source-only. Not ported. |
| `DummyCars/RailSignalContribution.cs` | Not among the DummyCars compile items. It duplicates the rail signal contribution. | Source-only. Bundled signals keep their P4 binding. |
| `core/world/road/Bus.cs` | `Bus : Car` with `draw` throwing `NotImplementedException`. The pinned tree has no `new Bus(` caller. | Source-only. No bus route, bus command or road vehicle simulation. |

`CityProfiles.Build` reads the factories from the prepared catalog's separate
`factories` registry. Both the server binding and the client generator fail if
either factory or menu registration changes. They also fail if a bundled
`roadAccessory` or `DummyCar` declaration appears, until that declaration has a
reviewed implementation. A forged road command that names either menu gets
`unavailableRoadBinding` in preview and `invalidPlacement` on commit, and the
save does not change.

## Optional content

The pinned non-free V2 set (`c8ec62e`) declares 197 road accessories and 108
dummy cars. All of them use the bundled classes above, and their recipe
validation is still pending.

| Plugin | `roadAccessory` | `DummyCar` |
| --- | ---: | ---: |
| `citybus.hermes` | 0 | 20 |
| `finito-web.freetrain.g_structure.road` | 57 | 56 |
| `info.hiyohiyo.riorio.freetrain.road.cars.chiname` | 0 | 8 |
| `jp.co.tripod.chiname.road.cars` | 0 | 24 |
| `jp.co.tripod.chiname.road.crosswalk` | 1 | 0 |
| `jp.co.tripod.chiname.road.signs` | 18 | 0 |
| `shikashika.freetrain.road.accessory` | 28 | 0 |
| `shikashika.freetrain.road.accessory.bridge` | 72 | 0 |
| `suzukams.jp.ne.aaacafe.f2.roadaccessory` | 21 | 0 |

Startup validation of the full canonical suite still stops before producing a
cache ([plugin startup](web-parity-plugin-startup.md#full-suite-conversion-boundary)).
Enabled optional packs serve authoring catalogs only and do not change the
world's gameplay profile. These definitions therefore stay with P2-03/EXTRA-06,
and no subset is activated silently. The browser help states that optional
items are not supported yet. No base asset, bus route or optional definition
was fabricated.

## Browser

The Road construction card shows a collapsed **Road accessories and cars** /
**道路アクセサリと自動車** disclosure. It lists **Road accessories** /
**道路アクセサリ** and **Cars** / **自動車**, each with **None installed** /
**項目なし**. Its help text explains that the bundled content supplies no items,
that optional items are not supported yet, and that roads have no moving cars
or buses. The disclosure has no button, field or link. The command registry and
toolbar add no tool. Since P9-12, the Road menu's **Accessories** and **Cars**
items open Road construction with this disclosure expanded and focused
([P9-12-A06](web-parity-workflow-inspectors.md#adaptations)).

Pressing Return on a focused disclosure summary in a tool card used to run the
card's primary action. The summary now handles Return itself, and this also
fixes the existing routing-help disclosure.

## Verification

- .NET: the registered factories and menus, empty definitions, a failure when
  an instance is declared, missing, duplicate or invalid registrations, Traffic
  accessory rejection of both menu and factory references, forged road
  commands with an unchanged save, and generated client/server profile parity.
- Deno: the generated client catalog, absence of declarations or render
  handlers, and EN/JA strings.
- Chromium: English desktop mouse use and narrow Japanese keyboard use open the
  disclosure and check its labels, counts and help. They confirm it has no
  control and the save is unchanged, and capture evidence.

[Validation](../tmp/p7-24-validation.json) is kept locally under ignored `tmp/`.
