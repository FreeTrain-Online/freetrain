# P7-29 mixed-city passenger service and seeded growth

P7-29 builds a legal mixed city only through game commands, runs real
passenger service on it, and checks that the city develops by the
source-derived rules of P7-25 to P7-28. There is no force-growth tool and no
scripted random value. The domain scenario is
`tests/FreeTrain.Online.Tests/MixedCityScenarioTests.cs`; the browser journey
is `web/tests/browser/mixed-city.spec.ts`. No production code changed.

## The city

An empty 64×64×16 world (flat ground at level 2, water level 0) starts at
minute 480, Sunday 08:00, with random seed 3. A `SessionHost` receives only
the commands the browser sends, each previewed first and committed at the
quoted price:

| Family | Command | Result |
| --- | --- | --- |
| Terrain | `editCorner` raise at (36,30) | One mountain occupant |
| Rail | `editRailway` (11–51, y 20) and (9–53, y 22), to the map's edges | Two parallel tracks |
| Stations | `editStationBuilding` at (20,21) and (40,21) | IDs 91 (west) and 92 (east) |
| Platforms | `editThinPlatform` ×4, roofed, length 4, heading east | Each hosted by its nearest station |
| Road | `editRailway` road, (30,8)–(30,34) | Two level crossings |
| Land | `tradeLand` buy, fence (hedge, north edge), cover (static farmland) | An owned, fenced 3×3 parcel and owned 3×3 farmland |
| Structures | `editFixedCity`: fixed house at (22,18), variable apartment height 3 at (42,18), half building at (38,24) | Two catalog sites and one owned half |
| Trains | `tradeFleet` two 3-car formations; `manageFleetController` create TAT; `assignFleetController`; `deployFleet` ×2 | One Simple and one TAT formation, one per track |
| Settings | `configureCitySettings` `landPriceScale` 2.5 | Accepted Owner setting |

Catalog buildings are unowned in the source; the half building, parcel,
fence host and farmland are owned. Construction spends no simulated time.

`landPriceScale` 2.5 is an ordinary accepted P7-28 setting. With the default
1, the land values this city reaches near its stations (10 to 40 over three
weeks) only open price windows for land builders, so no construction site
would occur in a test-sized run. At 2.5, land value 20 to 30 selects the
500,000 to 750,000 fixed buildings, and 40 gives an empty window.

## Seeded trace

The scenario advances the production minute (`MixedSessionState.AdvanceOneMinute`)
from 480 to 17,280. Milestones for seed 3 in the first delivery:

| Minute | Milestone |
| --- | --- |
| 482 / 488 | First train calls at the west and east stations |
| 768 / 806 | First imports |
| 2,302 | The fixed house completes into a real provider |
| 3,408 / 3,688 | First exports |
| 3,631 | The variable apartment completes |
| 8,640 | Saturday rotation; both stations get plans (strength ≈ 40, budget 8) |
| 8,700 onward | Blocked picks (platform rail) and twelve empty price windows |
| 13,140 | East plan selects fixed `{7775E0B1…}` (2×2) at (39,18) |
| 13,200 | FitPlace accepts: one automated, unowned, uncharged site; strength 0 |
| 13,857 | The site completes; its provider joins the east station's listener and raises its demand |
| 14,580 / 14,640 | West plan selects a 2×2 across its rail; FitPlace rejects it (integer-indefinite penalty) |

On 27 December 2026 the tracks were extended to the
[actual map edge](web-parity-fleet-movement.md#map-edge), where trains now
leave. The site is now built at 14,640 (same building and place) and completes at
16,532; the next plan's site, also by the east station, follows at 16,080. The
independent model below predicts that run as well.

Land value at both stations rises from 0 to at least 20 through committed
passenger feedback. Station-unload revenue is booked. The parcel, its fence,
the farmland and the half building keep their owners throughout.

## Independent model

The test predicts every whole hour without calling the development code:

- **Station scores.** From each day's counts it adds fifth roots and raises
  the weekly mean on Saturday. The live `Today`, `Yesterday` and
  `LastWeekPerDay` of imports, exports and train calls must match at every
  midnight.
- **Plans.** Midnight strength `(imports + exports × 0.1) × F_StrDiffuse` and
  budget; then each hour, in station-ID order: budget, the Start gate,
  `pickPlace` X then Y draws with the source amplitude, SelectStruct1's price
  window and transliterated halving searches, SelectStruct2's `Next(n)` and
  land-size draws, FitPlace's corner, ground and replaceability tests, the
  penalty, and the build's strength reduction.
- **Draws.** A probe copy of the saved `development` stream must equal the
  live stream after every hour.

The model reads land value, terrain and occupancy from the live world. It
covers only cells that are empty, owned, infrastructure or construction
sites; any pick or fit touching another unowned completed entity stops the
test as outside the model. None occurred before minute 14,640. Construction
stage timing is not modelled; the production lifecycle completes the site.

## Continuation

At each milestone (construction, both player completions, rotation, site,
completion, horizon) a twin reopened from the previous milestone's save must
produce identical bytes. The minute before the build, advanced once, must
equal the site save. A separate test, from the completion save, uses
commands to:

1. demolish the developed producer (its listener and demand go at once);
2. rebuild it from the catalog, as a new site that completes into a new
   provider attached to the east station;
3. disconnect both east platforms at 01:00 (the station records no call for
   240 minutes while the west station keeps serving), then reconnect them
   (calls resume).

After each step, 30 minutes from a reopened save match the live host.

## Browser journey

`mixed-city.spec.ts` loads the generated save from one minute before the
build (`mixedCity` fixture family, produced by the integrated test). An EN
desktop Owner and a JA 430×860 touch Observer:

1. read real service (calls and boarded passengers) in the station list;
2. step once with the N key on the focused map: the live state equals the site save;
   both pick the site on the map (Construction site / 建設現場, unowned site);
3. run at double speed, pause short of completion and step to the completion minute:
   the live state equals the completion save; EN picks the finished building
   (Completed, unowned, population rows); JA reads the raised demand;
4. reopen the downloaded save, then restart the backend: cash, bookings,
   owners, plans, queue and the complete live state are unchanged.

## Limits

- One pinned seed and one accepted setting. Other seeds build land only in
  three weeks at default settings.
- No variable-height development candidate is reached (variable prices start
  at 6,000,000 per area); the model rejects one if it occurs.
- Multiplayer conflicts, rollback injection and recovery belong to P7-30 and
  P7-31; capacity measurement to P7-32.
