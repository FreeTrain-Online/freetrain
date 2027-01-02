# P7-28 development settings and city information

Stable ExAV 2.1.1.12 (`883cf7d`, `trunk/core/world/development/`) registers
`DevelopConfigurePlugin` in `plugins/system/plugin.xml`. Its menu item
発展パラメータ調整 opens `DevelopConfigure`: eleven text boxes in three groups,
Apply (適用), Cancel (ｷｬﾝｾﾙ), Save settings (設定保存) and Load settings
(設定読込). Apply parses each box and assigns the `SearchPlan` and `LandValue`
statics in turn. A failed parse leaves the earlier assignments applied. Save
and Load copy `Core.options.devParams`, a local preference separate from the
world. `LandValueInspectorPlugin` (地価の検査) shows the pointed land value.

The port keeps the eleven values per world in `CityDevelopmentSettings`
(Save11, unchanged format). The browser has a **Development settings** panel
in the Game menu. Only the Owner applies changes. The domain is
`CitySettings` (`src/FreeTrain.Online.Simulation/CitySettings.cs`), the command
is `configureCitySettings` (`CitySettingsSession.cs`), and the panel is
`DevelopmentSettings.svelte` with `web/src/lib/city-settings.ts`.

## Fields

Source dialog groups and order, top to bottom. Labels keep the source Japanese
text, including its suggested ranges. The English wording is new and
follows the meaning. Each field also shows its source tooltip and the hint
label under it.

| Group | Field (wire) | Source static | Type | Default | Consumer |
| --- | --- | --- | --- | --- | --- |
| 地価 Land value | `bareConductivity` | `RHO_BARE_LAND` | float32 | 0.8f | Diffusion branch test and rho written by later voxel changes |
| | `diffusion` | `DIFF` | float32 | 0.99f | Bare-land diffusion `back*DIFF + tr*ALPHA*rho` |
| | `alpha` | `ALPHA` | float32 | 0.24f | Both diffusion branches |
| | `updateFrequencyHours` | `UPDATE_FREQUENCY` | Int32 | 10 | Deposit `amount*f/4`; interval of a newly activated timer |
| | `landValuePower` | `LAND_VAL_POWER` | double | (double)0.3f | `(int)pow(q, p)*10`: every land value, provider caps, development |
| 発展度 Development | `populationPower` | `F_PopAmpPower` | double | 1 | pickPlace amplitude `10 + (int)(pow(land, p)*s)` |
| | `populationScale` | `F_PopAmpScale` | double | 0.1 | Same |
| | `strengthDiffusion` | `F_StrDiffuse` | double | 0.2 | Midnight strength and Start's growth `s + s*(1-F)/7` |
| 建物価格 Building price | `landPriceScale` | `F_LandPriceScale` | double | 1 | SelectStruct1 price window |
| | `maximumPricePower` | `F_MaxPricePower` | double | 0.2 | FitPlace penalty and build strength reduction, `pow(x, 1/F)` |
| | `replacementFactor` | `F_ReplacePriceFactor` | double | 2.5 | Replacement threshold |

`F_PopAmpBase` (10) has no box and stays 10. The cadence is a whole number of
game hours. The other ten values are dimensionless coefficients or exponents.
The panel also shows the captured diffusion interval, for example "every 10
hours".

## Layout

Since 27 December 2026 (owner direction) the panel follows the source window. Land
value (地価) is on the left with the note under it; Development strength (発展度) and
Building price (建物価格) are on the right. Each label is right-aligned beside its
box, with the hint in a bar under the label. The bar was the Windows highlight color; the
port uses the color scheme's `primaryButton` surface. The source tooltip is a tooltip on
the row; touch screens do not show it, and the manual explains the settings. Save settings and Load settings are at the
lower left, Apply and Cancel at the lower right. The window is 880 px wide. A narrow
panel stacks the groups in the same order.

The note has the port's own text, because the values are saved with the world. The
growth switch, the diffusion interval and the status messages are not in the source;
they stay above the groups or next to the buttons. The panel's introduction and the
remark about the suggested ranges are in the manual ("Tune city development").

## Admission

The source labels' ranges, such as `(0.0～1.0)`, are hints. The port rejects
only values that break an actual calculation (CITY-D010). Every rule below
has a consumer and a test; there is no balancing range.

State-independent rules, mirrored in the browser so errors show per field:

| Reason | Rule | Fixture |
| --- | --- | --- |
| `invalid-number` | Not decimal text: no grouping, empty or other text | browser only |
| `nonfinite` | NaN, ±Infinity, or a double overflow such as `1e400` | settings-17–19 |
| `outside-float32` | A Single field outside float32 (`float.Parse` throws) | settings-12 |
| `nonpositive-or-noninteger-cadence` | Cadence below 1 or fractional | settings-0–4 |
| `outside-Int32` | Cadence above 2147483647 | — |
| `invalid-reciprocal-power` | `maximumPricePower` ≤ 0 or `1/value` not finite | settings-5, 6, 13 |
| `nonfinite-power-at-zero` | Negative `populationPower` or `landValuePower`: `pow(0, negative)` is infinite and zero land value is always reachable | settings-14, 15 |

The source label for the cadence suggests `>= 0`, but zero would register a
zero-length repeated callback in a newly created source world (settings-2).

Context rules, server only. The candidate is evaluated against the world it
would govern now:

| Reason | Check |
| --- | --- |
| `land-value-range` | Every cell's land value with the new power |
| `heat-diffusion-range` | One diffusion pass on the current heat |
| `price-window-range` | Price window at the lowest and highest current land value |
| `replacement-threshold-range` | Replacement threshold at the same two values |
| `negative-Next-bound` / `invalid-Int32-Next-bound` | pickPlace amplitude at both values (settings-7–11), and `Rand` reach at each current station |
| `strength-range` | Midnight strength for each scored station and the next growth of each plan |

These checks are monotonic or exact for the current state. A later state can
still overflow, for example after heat grows. The checked runtime arithmetic
then rejects that minute and the host halts with `minuteRejected`. Settings can
still be applied while halted.

A negative conductivity shows why some of this depends on the world. On a
flat field the next pass is finite. Once a road-like cell (rho above the bare
value) has a higher neighbour, the source takes the square root of a negative
product.

## Apply, Cancel, Save settings, Load settings

- **Apply** sends all eleven values with the values the draft started from.
  The server replaces all eleven at once or nothing. If the world's values no
  longer equal the draft's base, it rejects `staleRevision`. A context refusal
  returns `invalidInput` with `reason` and `fields` arguments, which the panel
  names. Identical values are an accepted no-op without a new revision.
  Return in a field applies; the panel's Apply is its default action.
- **Cancel** discards the draft. The source closes the dialog; the port panel
  stays open on the current values. The draft survives closing the panel and is
  discarded on world replacement.
- **Save settings / Load settings** use one preset in browser `localStorage`
  (`freetrain.developmentPreset.v1`), never the world. Save requires valid
  values. Load fills the fields only; Apply is still needed. A missing, corrupt
  or invalid preset loads nothing (CITY-D026).
- Applying never restarts, reschedules or duplicates the diffusion timer. A new
  cadence scales later deposits (10→4 changes the factor from 2.5 to 1); the
  timer keeps its captured 600-minute interval (CITY-D011). A new bare
  conductivity does not rescan rho.
- A new land-value power refreshes provider land values and their spatial
  revisions in the same successor, so station demand caps follow at once.

Operators and Observers see the live values read-only, with the reason. The
panel follows other Owners' changes while no draft is open. An open draft whose
base changed shows a conflict; Cancel shows the current values again.

## Adaptations

- **CITY-D025.** The source `LandValue` exists from world creation. The port
  activates the city at its first land-value consumer. Apply on an inactive
  city activates it first, capturing the default 600-minute interval, then sets
  the values in the same successor.
- **CITY-D026.** The source dialog shows `{0:0.00}`/`{0:0.000}` text, so Apply of
  an unedited dialog changed `LAND_VAL_POWER` from (double)0.3f to 0.3. The
  port shows the shortest text that reads back to the stored float32 or double,
  for example `0.30000001192092896`. Single fields are parsed, compared and
  sent as float32. Snapshots may write them as float text (`0.24`); that
  compares equal to 0.24f. The source's unsaved preset is eleven zeros; the
  port's Load with no preset changes nothing.
- The source dialog's note says the values are kept in FreeTrain's preferences,
  not game data, and reset to defaults on restart until Load. The port's help
  says they are rules of this world, saved with it.

## Extension: Enable city growth

Not in ExAV, which always develops. Owner request (2026-12-14): an **Enable
city growth** checkbox at the top of the panel, checked by default. It is a
per-world rule like the eleven values (`CityDevelopmentSettings.GrowthEnabled`).
It is applied with Apply, Owner-only, in the same compare-and-set. Zero
strength diffusion only nearly stops growth: an in-flight plan can still build,
and a rejected fit's penalty can re-seed strength until midnight. So the
switch is explicit.

- While it is off, the hourly development call processes no search plan: no
  phase or budget change, no `development` random draw, no build or rebuild.
  The development timer, midnight strength/budget refresh, land-value
  diffusion and deposits, construction-site progress and player placement are
  unchanged. Turning it on again resumes each plan where it stopped, against
  the current world (a saved Build re-runs FitPlace).
- Wire: optional `growthEnabled` in `CitySettings` and `CitySettingsValues`.
  Absent means enabled, and snapshots and saves write it only as `false`. Saves
  and fixtures from before the switch are byte-identical and read as enabled.
  The browser always sends it explicitly.
- Presets (`freetrain.developmentPreset.v1`) keep the eleven values only, and
  Load leaves the checkbox as it is.
- Everyone sees "City growth is paused in this world." while it is off.

## Extension: Growth stops when the world is nearly full

Not in ExAV, which has no such limit. Loading refuses a world of more than 8,192 objects (every building,
station and platform, and every voxel of city ground, road and track), so a grown city could be saved but
not opened again. Owner decision (2026-12-28), in every world and with every rule on or off:

- **City.** From 7,000 objects (`CityDevelopmentSearch.MaximumObjects`) the hourly call processes no search,
  as with Enable city growth off. One field can still pass the mark by up to 24 cells. Growth resumes when
  objects are removed.
- **Player.** A command that would leave more than 8,192 objects is refused as `worldObjectLimit`
  (`MixedWire.ValidateAdmission`), and nothing with more can be saved.

## Extension: Let the city build roads

Not in ExAV, where development never looks at roads. Owner request (2026-12-28): a
**Let the city build roads** checkbox below Enable city growth. It is a per-world rule
(`CityDevelopmentSettings.CityRoads`), applied like the growth switch. The code is
`src/FreeTrain.Online.Simulation/CityRoads.cs`.

The street layout (station avenue, parallel main street, spacing, joining) follows ExAV's
unused `experiments/RoadSimulator`. Its growth loop is not used: a road is laid only when a
selected building has no place beside one. While the rule is on:

- **Siting.** After a building is selected, it moves to the nearest accepted position
  beside a street, at most 6 cells away along each axis. Order is Manhattan distance, then X, then
  Y; no random number is drawn. `Selected.Site` and `Scanning` move together. Track ballast
  does not count as a street.
- **Laying.** Without such a position, the city lays one road during hours 1 to 3 and the search
  starts again. The search needs at least three hours to select another building, so a station lays
  at most one road a day and no extra state is saved. Later in the day the building is dropped, to
  wait for the next road. Only when no road can be laid does the building keep its own position.
- **Station streets.** With no street within 8 cells of the station, the city lays two-lane streets in
  one of three shapes (owner request, 2026-12-28; `CityRoads.Shape`). The station's position picks the
  shape, so no random number is drawn and nothing is saved. Where that shape has no room, the next one
  in the order T, U, E is tried. A street behind the station's track counts only when a level crossing
  within that range leads to it (`CityRoads.Served`). Otherwise the side away from an existing street
  would stay without, because extensions do not cross platforms or more than two tracks.
  - **T:** an avenue (normally 4 cells) and a main street of up to 13 cells across its end.
  - **U:** a street of 7 cells along the front of the station, and a side street away from the station
    at each end.
  - **E:** the same with a street of 13 cells and three side streets. In both, side streets are 6 cells
    apart and 6 long, or all equally shorter, down to 4.
  - The back of a U or an E runs on to a street straight ahead within 12 cells, usually that of the
    next station on the line. Without this, neighbouring stations often kept separate networks.
- **Extensions.** Otherwise it is one 6-cell block from an existing street at the building's level,
  the player's streets included, or up to 12 cells to join a street ahead. It must bring the network
  nearer to the building, stay 6 cells from parallel streets, and cross at most one line of one or two
  straight tracks. Continuing a street keeps its road type; branches are one-lane.
- **Space kept clear.** Buildings leave one block ahead of and beside every street end, one block beyond
  every corner, and beside a straight street at every 12th map column or row. Without this the
  frontage closes and the network cannot branch.
- **Cost and ownership.** The road goes through the player's road tool rules but books nothing. It is
  an ordinary road: the player can remove it, and it may be laid again. Development never replaces it.
- **Cap.** The city stops at 2,048 road voxels in the world (the player's count too), or when track
  and roads together reach 6,144 of the 8,192-voxel limit.
- **Obstacles.** A rejected fit costs only that attempt. Without the rule, ExAV's penalty
  (CITY-D023) stops the station until midnight.

While it is off, development is unchanged from before the switch.

- Default: on when a world's city first becomes active and, since 28 December 2026 (owner
  decision), in newly imported ExAV worlds. Off in saves whose city predates the switch,
  worlds imported before then included. An older save that has no city yet therefore
  also starts with it on.
- Wire: optional `cityRoads` in `CitySettings` and `CitySettingsValues`. Absent means off,
  and snapshots and saves write it only as `true`. The browser always sends it.
- Presets keep the eleven values only, and Load leaves the checkbox as it is.

## Extension: Balance which buildings appear

Not in ExAV, which draws one entry from a flat list. Owner request (2026-12-28): a **Balance which
buildings appear** checkbox below Let the city build roads. It is a per-world rule
(`CityDevelopmentSettings.BalancedGrowth`), independent of the road rule. The code is
`src/FreeTrain.Online.Simulation/CityChoice.cs`. While the rule is on:

- **Designs.** The city draws a design, then one of its variants, each with equal chances. In ExAV a
  structure with 72 colours and rotations has 72 chances, and farmland has 25. One GenericStructure is
  one design; so are the tiles of a land set together with the random lands that mix them. Structures
  of the legacy types (`commercial`, `varHeightBuilding`) have no parent, so each is its own design.
- **Whole price window.** Every builder in the window can be drawn. ExAV's halving search can miss the
  first or last ones, and an empty pool takes entries away from the other one.
- **Price window.** It runs from the land price ÷ 2.5 to the land price × 2.5 per cell (at least 15 land
  value points above it), where the land price is land value × `landPriceScale` × 10,000. ExAV offers
  100% to 120%, which holds nothing at land values 60 to 80 and 120 in the bundled set.
- **Replacement.** An unowned building or field makes way once it costs less per cell than a third of
  the land price, all floors included, and only for a building that costs more per cell. The limit
  scales with `replacementFactor` (default 2.5). ExAV compares the V2 price with an unscaled land
  price, so it never replaces anything in practice. The step between ÷ 2.5 and ÷ 3 keeps new buildings
  from being replaced at once. What the player owns, building sites, roads and track stay.
- **Costs.** The player does not pay the demolition fee for the city's own replacements (ExAV charges
  500,000 per cell). A plan that meets an obstacle costs only that attempt, as with city roads.
- **Repeats.** A design that stands within 6 cells is drawn only when there is no other.
- **Farmland limit.** Fields are left out when city land, the player's included, would cover more than
  a tenth of the 17 x 17 cells around the place, counting 16 cells for the new field. They are
  also left out where the land price is above 750,000 per cell: ExAV prices rice fields like small
  houses, and they would appear in the town centre.
- **Nothing suitable.** The search starts again at once, without ExAV's extra hour in `End`.

While it is off, selection, its random draws, replacement and fees are unchanged.

Separately from the rule, 15 bundled buildings cost a tenth of their ExAV price in every world: the 1×3,
2×2 and 3×2 condominiums of `miha`, the Mirror Buildings and factory of `nokto`, the `ryokounotomo`
condominium, the 4×2 apartment building of `others` and the six small mixed-use buildings of `c477`. Other bundled buildings had already been brought
down that way. Towns therefore reach these at lower land values, also while the rule is off.

The effect hint of the rebuilding price coefficient now says that larger values make rebuilding *more*
likely, with the rule on or off. ExAV's hint (`DevelopConfigure`, 大きくすると建て替えが起こりにくくなります)
contradicts its own calculation and tooltip.

- Default, wire format and presets work as for Let the city build roads. The field is `balancedGrowth`.

## Information

Building, ownership, population and construction information stays read-only
in the Selected object panel:

| Row | Source | Port |
| --- | --- | --- |
| Building | `Structure.name`: definition name; ConstructionSite 建設現場 | Localized definition name, prefixed by Construction site while building |
| Owner | `SubsidiaryCompany.isOwned` where available, otherwise `Entity.isOwned` | Your company or None. Half-tile buildings retain development protection regardless of the owner |
| Land value | `World.landValue` | The current value at the building’s location in yen, from its population report or a land query for buildings without a population |
| Residents/outgoing/incoming | `PopulatedStructure` | Existing P7-13 rows |
| Construction progress | ConstructionSite voxels | Existing P7-07 row |

For terrain, the panel shows the terrain (Ground, Slope, Cliff and so on) and its
ground cover: the farmland, ricefield, greenhouse, forest species or creek there,
or None. Water, terraces and underground cuts have no ground cover row. Pack,
contribution and recipe IDs and rail pattern numbers are not shown; author and
plugin credits are. `web/src/lib/ground-cover.ts` resolves the cover.

Search plans, phases, the ULV cache and fixtures stay internal. No player
control forces growth or shows search state.

## Verification

- `CitySettingsTests`: all 20 reviewed settings fixtures, including the
  captured 600-minute interval and deposit factors 2.5 and 1. It also covers
  context refusals and finite values outside the suggestions; the next
  production SelectStruct1 using an applied price scale, with exact reopen;
  provider land-value refresh after a power change; and Owner-only host Apply
  with operator/observer, stale, static and context refusals leaving save bytes
  unchanged, no-op, float-text compare and reopen. The growth-switch test
  covers a paused hourly call leaving an accepted fit unbuilt and unchanged,
  resume building at the next hour, exact reopen, the wire writing only
  `false`, and stale-switch conflict.
- `web/tests/city-settings.test.ts`: the 17 state-independent fixture checks
  mirrored in the browser, exact text, parsing, presets and EN/JA coverage.
- `development-settings.spec.ts` (Chromium): EN Owner local error, context
  refusal, Return Apply, timer unchanged; JA narrow Observer read-only and live;
  another Owner command makes the draft stale; Save/Load preset; growth switch
  off by Apply, shown to the JA Observer; backend restart with exact save bytes.
- `city-rendering.spec.ts` real-site test: site and completed owner name and
  ownership rows in EN and JA.
