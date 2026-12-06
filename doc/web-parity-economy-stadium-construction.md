# P8-17 stadium producer, construction and rendering — 6 December 2026

P8-17 makes the soccer stadium a real city structure. The new **Soccer stadium**
tool (toolbar, shortcut K) builds one on a level 10 × 6 site. It is free to start;
construction advances with shared time like any city building, and when it
completes the stadium pays its ¥330,000,000 price under the team genre, opens its
season (four weekend fixtures, the 30-day decay and the new-year reset) and starts
supplying passengers to stations within 20 voxels. The same tool removes a
completed stadium, with the source demolition charge, and every game and timer it
owns ends with it. Delivered at bundled browser/portable scope.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`:
`plugins/org.kohsuke.freetrain.soccerStadium/` (`plugin.xml`, `ContributionImpl`,
`StructureContributionImpl`, `PlacementController`, `StadiumStructure`,
`PopulationImpl`) with `core/controllers/structs/FixedSizeStructController.cs`,
`core/world/structs/{PThreeDimStructure,Structure,ConstructionSite}.cs` and
`core/world/rail/SpecialStationListenerImpl.cs`. The P8-01 contract (ECON-D026–D031)
and the [P8 city handoff](web-parity-p8-city-handoff.md#special-providers-and-the-stadium)
fix the rules.

Save 14 and protocol 17 keep their numbers; see [Formats](#formats-and-content-identity).

## Source and port

| Source | Port |
| --- | --- |
| `plugin.xml` anonymous `StructureContributionImpl` (a `FixedSizeStructureContribution`: 10×6, height 2, price 330,000,000, `<capacity>` 40,000, `stadium.bmp` with `stadium_n.bmp` at night, `PopulationImpl`) | A fifth city structure family, `CityStructureKind.Stadium`, bound by `CityProfiles` with its `Capacity`. Development never sees it (anonymous; `CityDevelopment` reads only fixed/variable). The catalog compiles its sprite with the fixed 3D loader (`content_recipes.py`): 120 cells, 75 visible frames. |
| `ContributionImpl.showDialog` → `PlacementController` (a `FixedSizeStructController`): place or remove mode | `StadiumControls.svelte`; both modes use the shared `editFixedCity` command. |
| `FixedSizeStructController.onClick` → `canBeBuilt(loc, player)` → `new ConstructionSite(...)`; `PThreeDimStructure.canBeBuilt` (silently reclaimable occupants, ground level = z under every cell) | `FixedCityConstruction.Preview` with the `LegacyPlayer` caller, the only caller a stadium admits (catalog and automated callers are refused). Silently reclaimable owners are reclaimed in the same successor; no spend at placement. |
| `ConstructionSite` → `CompletionHandler.handle` → `StadiumStructure` constructor: voxels, `SpecialStationListenerImpl` (attaches), decay `registerRepeated(30 days)`, `spend(price, GENRE)`, new-year one-shot, four fixtures | `CityConstruction.CompleteStadium`: the completed owner (owned, no subsidiary, value = price), its producer, the special listener, then `StadiumSeason.Open` (P8-04) and one `stadiumCompletion` spend under サッカーチーム, all in one successor. |
| `SpecialStationListenerImpl`: reach `withinSpecialReach` (20), share `population / stations.Count` uncapped, four stations, the fifth replacing the farthest | The listener's provider is the new `city-stadium` input: always special, no land value or size factor, population `StadiumPopulation` = the stadium's `Base`/`Entering`. Attachment, advertising, the cube/sphere asymmetry and STATION-D003 are the existing `StationCatchment`. |
| `PopulationImpl.populs/enters` read live by the listener | The provider stores them. An economy successor that changes a stadium's `Base`/`Entering` (game day, +1 h, +3 h) rewrites its provider and advances the owner's revision in the same successor (`StadiumListeners.Sync`). |
| `PlacementController.isSelectable/remove` (only a `StadiumStructure`) → `StadiumStructure.remove` → `PThreeDimStructure.remove` (`spend(500000 × 10 × 6, SUBSIDIARIES)`), unregister future games, decay, new year; `specialstationListener.onRemoved()` | `FixedCityConstruction.PreviewRemoval` / `CityConstruction.Remove`: 30,000,000 under Subsidiaries (finding ECON-F006 below), owner, producer and both listener directions removed, and `EconomyGraph.Retaining` drops the stadium with every callback it owns. The browser tool selects only a completed stadium; a construction site is cancelled through the existing site cancellation, with no charge. |
| `isOwned` true, `isSilentlyReclaimable` false | Land purchase reports the stadium `owned` and leaves it; other placements on it are refused. |
| `PThreeDimStructure.VoxelImpl.draw`, `StadiumStructure.heightCutColor` (51,115,179) | `CityRenderPlan` draws the fixed-3d recipe (day and night art from the prepared surfaces) and cuts to `#3373b3`. Picks use the prepared alpha masks. |

## Decisions applied and findings

- **ECON-D026 (retain).** Same legality, completion-time booking, protection and
  removal through the P7 construction lifecycle. The removal booking follows the
  source (ECON-F006).
- **ECON-D027/D028 (retain).** `StadiumSeason.Open` runs on the completion minute's
  live clock and `stadium` stream: decay, new year, then per fixture `Next(2)` and
  `Next(18)`. The 92 P8-02 schedules remain its witnesses (`EconomySchedulerTests`).
- **ECON-D029 (plan adaptation).** Removal cancels every stadium-owned callback in the
  same successor, including record timeouts and audience phases that the source left
  registered (P8-02 `upkeep-remove`, adapted `remaining: []`). Empty names show the
  localized contribution name (the inspector shows **Soccer stadium**).
- **ECON-D031.** Build and remove need a mutating role; Observers are refused before
  dispatch (`notAuthorized`), and their tool button is disabled.
- **Finding ECON-F006 (P8-01/P8-02 misreading, corrected to the source).** ECON-D026
  and the P8-02 `upkeep-remove` fixture recorded stadium removal as free. The pinned
  `StadiumStructure.remove` calls `base.remove()`, and `PThreeDimStructure.remove`
  spends `STRUCTURE_DESTRUCTION_UNIT_COST × size.x × size.y` = 500,000 × 10 × 6 =
  **30,000,000 under Subsidiaries**, as it does for every fixed city structure. Under
  the fidelity policy the port books it. The fixture's `source` and `adapted`
  bookings now carry that spend (its oracle and digest were regenerated; the bank and
  stock trace records re-sealed their fixture hash). Recorded in the
  [contract addendum](web-parity-economy-contract.md#addendum-econ-f006-stadium-removal-booking-6-december-2026);
  the review JSON is unchanged.

## Formats and content identity

- **Catalog.** The stadium's recipe was `metadata` (no frames) because the compiler
  only knew commercial/station/stationary sprites. It is now `fixed-3d`; the catalog
  hash moves from `dff35572…` to `0d444d7e…`. The new hash is substituted in the
  current protocol/browser fixtures, saves, `stock-en.json`, the backend expectations
  and the generated profiles. Historical saves are unchanged. With the previous hash
  substituted before hashing, all 13 pinned tests (18 backend hashes, 105 construction
  guard and 11 capacity values) reproduced their old values; the 122 distinct hashes
  were then re-pinned (`tmp/p8-17-pins-legacy.log`, `tmp/p8-17-repin.py`).
- **Save 14 / protocol 17, additive.** The provider `input` enum gains `city-stadium`
  in `schema.json` and `save-v14.schema.json`, and a city structure may now name the
  stadium definition (no subsidiary, `legacyplayer` caller). Earlier files remain
  valid. Any world carrying a stadium names the new catalog, which earlier builds
  already refuse as `incompatibleSave`, so no version bump was needed. No command or
  snapshot field was added: the tool uses `editFixedCity`.
- **Validation.** Server (`CityGraph`, `EconomyGraph`) and browser (`validCity`,
  `validEconomy`) agree: a stadium's host is its own completed stadium structure with
  that capacity; every completed stadium has its stadium state and its listener; the
  listener's provider is exactly `city-stadium`, special, land value 0, sizes 1, with
  the stadium's `Base`/`Entering`. `city-stadium` is the only special city input.
- **Test worlds.** Detached economy tests that opened stadiums on a fixed placeholder
  host now install a real completed stadium with its listener (`StadiumTestHosts`).
  The committed `economy-v14.json` and `bank-v14.json` web fixtures were regenerated
  from their producers. One equal-time case (a later-registered stadium with a lower
  id) is now unreachable, because ids are allocated at completion.

## Browser

- **Tool.** **Soccer stadium** (サッカースタジアム, K) shows the source description, the
  dimensions, price and capacity, Build/Remove modes, X/Y/level with automatic ground
  level, map picking (ground while building; the stadium sprite itself while
  removing), a server review with status, cost and cells, Confirm and Cancel. A
  placement review says the price is charged at completion. Strings are EN/JA; the
  tool name and description are the source `ContributionImpl` literals. The
  structure name has a reviewed EN content entry ("Soccer stadium", donor "Soccer
  Stadium").
- **Rendering.** The stadium and its construction site draw through the existing city
  renderer, day and night, with exact alpha picks and the blue height cut.
- **Not yet.** The property dialog (names, reinforce/PR, record, results, fixtures)
  is P8-19. Season traces with the live stadium are P8-18; service by trains is P8-20.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests
cd web && deno task check && deno task test
deno task build && deno task test:browser:run stadium.spec.ts
python3 -m unittest discover -s scripts/tests
python3 scripts/economy-fixtures.py --check [--source-root <archive>]
python3 scripts/review-economy.py --check [--source-root <archive>]
python3 scripts/prepare-bundled-content.py --check [--source-root <archive>]
python3 scripts/reconcile-city-delivery.py --check
```

`StadiumConstructionTests` (8) drive production code on a 64 × 24 world with a real
station:

- placement: catalog and automated callers refused; a site of 120 cells, unowned, no
  subsidiary, no spend, no listener and no economy; the station's voxel and a
  non-level site refused; a bought land property reclaimed in the same successor;
- natural completion: owned, no subsidiary, entity value 330,000,000; one
  `stadiumCompletion` spend of 330,000,000 under the team genre; strength and
  popularity 30, `Base`/`Entering` 10, four fixtures and six stadium callbacks queued;
  eight `stadium` draws; the special listener attached 19 from the station with
  demand 10; the producer; exact reopen;
- creation order: five earlier stations at 19, 16, 14, 11 and 8 give the listener
  `[8, 16, 14, 11]` and demand `[0, 2, 2, 2, 0]` (the farthest replaced, no reverse
  membership for the newcomer); a station built after the stadium joins through the
  footprint cube (anchor 23 away) while the same station built first does not; a
  house at the same distance stays outside the ordinary reach;
- game day: entering audience/3, then +1 h outgoing audience/3 (demand follows), then
  +3 h back to 10/10, the owner's revision advancing with each change; the game-day
  receipts; a world reopened one minute before the game stays byte-identical;
- removal mid-season (after the first game's return start): one 30,000,000
  Subsidiaries spend, no stadium state, no `economy/stadium/` callback, no listener,
  producer or entity, demand 0, exact reopen; a site cancelled with no booking;
- protection: other placements refused, land purchase reports `owned`, a missing
  state or stale listener population rejected, `city-stadium` never ordinary;
- the shared command: preview cost 0 and 120 cells, a height refused, Observer
  `notAuthorized`, a site; removal preview 30,000,000 and the removal;
- browser fixtures equal fresh production output.

Web `tests/stadium.test.ts` (4): the definition and the fixture's stadium, listener
and state; eight forged snapshots rejected; tool queries (place, remove, outside,
another company); 75 visible frames day and night with owner picks and the
`#3373b3` cut.

Chromium `stadium.spec.ts`: EN desktop Owner, JA narrow touch Operator, EN Observer.
The Owner reviews an occupied site (refused) and a free one (¥0, charged at
completion, 120 cells) and builds; the Observer's button is disabled and its command
refused; peers see the site. On the production site one minute before completion,
one Step equals the oracle snapshot, spends ¥330,000,000 and raises station demand
from 0 to 10 for both peers. The JA Operator picks the stadium sprite by touch,
reviews ¥30,000,000 and removes it: no state, callbacks or listener remain and demand
returns to 0. Save reopen and a checkpoint restart reproduce the world exactly.

## Handoff

- **P8-18.** `StadiumSeason` already runs on the live stadium, and the listener now
  follows `Base`/`Entering` (`StadiumListeners.Sync`). Prove the seeded multi-season
  traces against P8-02 with the real stadium and exact continuation; ECON-D034 still
  applies.
  *Delivered 6 December:* [stadium seasons](web-parity-economy-season.md).
- **P8-19.** `investStadium` and the stadium quote exist (P8-05). Add renaming and the
  property panel; `StadiumState.StadiumName` and `TeamName` are already saved. The
  inspector already shows the localized name for an unnamed stadium.
  *Delivered 6 December:* [stadium properties](web-parity-economy-stadium-properties.md).
- **P8-20.** The special listener supplies `Base` to its stations (uncapped,
  divided by stations). Serve it with real trains and predict demand and receipts.
  *Delivered 6 December:* [stadium passenger service](web-parity-economy-stadium-service.md).
