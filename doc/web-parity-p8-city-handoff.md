# P7 city interfaces for P8 — 1 December 2026

This consuming contract accompanies [P7 acceptance](web-parity-p7-acceptance.md).
The current contract is Save11/protocol13. Every interface below runs in
production with real city owners, real station logs and real accounts. P7
supplies the minimum ownership, valuation, booking and scoring that the source
requires. It does not supply subsidiary markets, financial reports, banking,
stocks or stadium events. P8 must consume these interfaces as they are. It must
not replace them with test adapters, constant valuations or fixture supply.

## Ownership, subsidiaries and value

[CityState](../src/FreeTrain.Online.Simulation/CityState.cs) holds every city
owner in the shared spatial index:

- `CityStructure(Id, Revision, Definition, Location, Height, Owned, Subsidiary,
  Halves, Construction, Caller)`.
- `CityGround(…, Owned, Variant)`, `CityProperty` and `CityFenceHost`.

`Owned` is the player's protection flag. Catalog construction and land purchase
set it; automated development never does. The subsidiary shares the structure's
stable ID. There is no separate subsidiary registry.

| P8 action | Existing interface and required behavior |
| --- | --- |
| Read market value | `CitySubsidiary(MarketPrice, TotalLandValue, Callback)` on each completed fixed, variable or half owner. A site has no subsidiary and its entity value is 0. `CityGraph.StructurePrice(s)` gives definition price × height, or the sum of half unit prices. The ULV entity value uses `StructurePrice` for variable owners and `MarketPrice` for others. |
| Repricing | [CityValuation](../src/FreeTrain.Online.Simulation/CityValuation.cs): `Profit(structurePrice, landPrice)` and `Reprice`, which applies the source cumulative `price += structure + land + 10 × profit` (CITY-D015). Completion initializes the subsidiary from zero. The repricing callback `city/subsidiary/{id}` reruns every 14–28 days, drawn from the saved `time-length` stream, under operation `citySubsidiaryReprice` with no booking. |
| Removal | Demolition and reclamation cancel the subsidiary callback in the same successor as the owner, providers and listeners. A rebuilt owner gets a new ID and a new subsidiary. |
| Land trade | [LandTrading](../src/FreeTrain.Online.Simulation/LandTrading.cs) `Preview`/`Commit`, bounded to 4,096 cells. Purchase reclaims unowned whole owners in X-outer/Y-inner order and books each removal fee. Sale earns current land value (CITY-D005), with no acquisition-price input. |
| Commit | Use the detached `MixedConstructionState`/`MixedSessionState` successor and the existing authority/receipt boundary. Never mutate a live owner. |

P8 owns subsidiary lists, purchase and sale, market history and the stock/
banking systems that read these values. The `subsidiaries`, `stock-economy`,
`stock-effects` and `stock-tables` random streams are reserved in
[RandomStreams](../src/FreeTrain.Online.Simulation/RandomStreams.cs) and saved
today, but never drawn. P8 must specify each draw's order before it uses one.

Independent witnesses: `CityStateTests` (three cumulative valuation traces from
the P7-02 fixtures and checked overflow), `CityConstructionTests` (subsidiary
callback lifecycle), `LandTradingTests` (six source vectors, current-value sale,
listener teardown) and `CityDevelopmentCandidateTests` (ULV per-cell sums and
whole-entity deduplication).

**P8-09 consumption (4 December).** Repricing now assigns the current valuation
(ECON-D010, superseding CITY-D015's `price +=`) and draws the `subsidiaries` listing
for unowned companies in every city world. Buying or selling toggles `Owned` for
fixed and variable owners. See the [subsidiary market](web-parity-economy-subsidiaries.md).

## Ordered bookings and account history

[ConstructionAccounts](../src/FreeTrain.Online.Simulation/ConstructionAccounting.cs)
appends one `AccountTransaction(Sequence, WorldRevision, AbsoluteMinute,
Operation, Genre, Expenditure, TopUps, CashAfter, Revenue)` per source spend or
earn call. Genres keep their source GUIDs: RailService, RoadService,
Subsidiaries and Others. `AccountHistory`/`AccountRecorder` keep the source
per-genre `TransactionHistory`: today, month, year, yesterday, last month and
last year, plus 32-day and 13-month windows. Rollover runs lazily at each
midnight, with the April fiscal year. `Compact()` folds entries beyond the
journal window (the 8,192-entry admission limit) into the baseline. Cash,
sequence and source totals are unchanged by compaction. `HistoryAt(now)` gives
the totals P8 reports must read.

City bookings that P8 reports must group without reordering:

| Operation | Genre | Source amount |
| --- | --- | --- |
| `cityConstructionStart` (catalog player) | Subsidiaries | Definition price × height, or half unit price |
| `cityConstructionRemoval` | Subsidiaries | 500,000 × area; 300,000 for the last half |
| `cityHalfCreate` / `cityHalfEdit` | Subsidiaries / none | 2,500,000 initial; free addition and partial removal |
| `cityDevelopment` | Subsidiaries | 500,000 × area per replaced owner; automated sites are uncharged |
| `landPurchase` / `landSale` | Subsidiaries | Current value per cell plus nested removal fees / current value earned |
| `staticGroundConstruction` (static, farm, rice, greenhouse), `forestConstruction`, `creekConstruction`, `fenceConstruction`/`fenceRemoval`, `landBulldoze` | Subsidiaries | Per selected area, per success or per removed owner, as each source entry point books; fence lines are free and rectangles book per selected cell (CITY-D014) |
| `staticGroundRemoval`, `groundCover` (general removal) | none | Free removal is a no-booking call |
| `roadBuild` / `roadRemoval` | RoadService (RailService for rail ballast builds) | Source per-cell charge |
| `citySubsidiaryReprice`, `cityConstructionProgress`, `cityConstructionCompletion` | none | No spend call; distinct from a zero-amount receipt |

Keep the distinction between no booking and a zero booking. Keep the
same-revision grouping of one atomic command. Keep the passenger fare, which is
booked as RailService before the same move's operating expense (see the
[P6 handoff](web-parity-p7-p8-station-handoff.md)).

Independent witnesses: `AccountJournalTests` (rollover, April year end,
compaction equivalence), the fixed, variable and half construction tests, the
land trading and ground tests (literal ordered receipts), and
`MixedCityContinuationTests` (accounts compared by name and canonical bytes
across 62 branches).

## Station transport, growth and settings

`StationBuilding.Imports`, `Exports` and `Trains` are `StationTransportLog`s:
Today, Yesterday, ThisWeek and LastWeekPerDay.
[StationStatistics.Day](../src/FreeTrain.Online.Simulation/StationStatistics.cs)
adds the fifth root of today at midnight. On Saturday it stores the fifth power
of the seven-day mean. Train calls count zero-supply calls and not unique
formations.

[CityDevelopment.Growth](../src/FreeTrain.Online.Simulation/CityDevelopment.cs)
gives strength `(imports + 0.1 × exports) × StrengthDiffusion` and budget
`(int)trains`. [CityDevelopmentSearch.Midnight](../src/FreeTrain.Online.Simulation/CityDevelopmentSearch.cs)
creates or updates one plan per station with train calls, in station-ID order.
The hourly timer is due on whole hours (CITY-D024).

`CityDevelopmentSettings` keeps the eleven DevelopConfigure fields. Only an
Owner changes them, through `configureCitySettings`. `CitySettings.Admit` and
`Context` reject arithmetic hazards atomically. No Apply reschedules a timer
(CITY-D010/D011/D025/D026). P8 reports may read these values. Any P8 setting
that changes growth must join the same atomic admission instead of adding a
parallel store.

Independent witnesses: `StationStatisticsTests`, `CityDevelopmentSearchTests`
(EXAV-SCN-023 phases, 72-hour oracle traces for three seeds), `CitySettingsTests`
and `MixedCityScenarioTests`, whose independent model predicts every midnight
score and hourly step for seed 3.

## Special providers and the stadium

[StationProvider](../src/FreeTrain.Online.Simulation/Population.cs) already
supports `Special = true`. A special provider listens within distance 20 rather
than 10, and its station share is uncapped. `Population` kind
`StadiumPopulation` returns `Base` for outgoing and `Entering` for incoming;
`PopulationBindings` binds the source stadium population at 10/10. Today only a
`controlled` input may be special. City producers (`city-fixed`,
`city-variable`, `city-half`, `city-ground`) are rejected if special.

The two bundled soccer stadium structures, their art (two sheets) and their 40
source strings are P8-owned in the [delivery bindings](parity/city-delivery.json).
To deliver the stadium, P8 must:

1. Add a reviewed producer input (for example `city-stadium`) and its codec. Do
   not relabel the controlled provider.
2. Build the stadium through the existing `CityConstruction` lifecycle, with the
   source caller booking and completion attachment.
3. Drive `Entering`/`Base` from a scheduled game calendar that uses the reserved
   `stadium` stream, in source draw order, inside the detached minute.
4. Specify team, capacity, reinforcement and PR state, game history and results,
   with independently expected outputs.

The listener asymmetry and the atomic-effect rules in the P6 handoff apply
unchanged.

**P8-17 update (6 December).** Items 1 and 2 are delivered: the `city-stadium` input
(special, no land value) and its codec, and stadium construction through
`CityConstruction` with completion-time booking and listener attachment. The game
phases already drive `Base`/`Entering` on the listener; item 3's trace proof and item
4's properties remain P8-18 and P8-19. See the
[stadium construction](web-parity-economy-stadium-construction.md).

**P8-18 update (6 December).** Item 3 is delivered. Seeded multi-season traces drive
`Entering`/`Base` from the game calendar on the `stadium` stream in source order. They
are checked against an independent model, with the listener population, demand and
owner revision checked at every phase. Item 4's properties remain P8-19. See the
[stadium seasons](web-parity-economy-season.md).

**P8-19 update (6 December).** Item 4 is delivered. The property dialog shows and edits
the team (stadium and team names, reinforcement and PR), the season record, results
and fixtures, with independently expected values in `StadiumPropertiesTests` and the
browser spec. See the [stadium properties](web-parity-economy-stadium-properties.md).

**P8-20 update (6 December).** A real station and train now serve the stadium. The
special listener supplies `Base` to the one station in reach. The post-match crowd
boards packed, pays its fare at the next station and shows in the transport logs,
which development reads at midnight. An independent model
([`economy-stadium-service.json`](parity/economy-stadium-service.json)) predicts every
hour and train call across two games, and `StadiumServiceTests` and the browser spec
match it. See the [stadium passenger service](web-parity-economy-stadium-service.md).

Independent witnesses: `StationDemandTests` (special range and uncapped share,
creation-order traces) and `StationPassengerExchangeTests`.

## Later phases

- **P8 consumers:** subsidiary market and history panels; day, month and year
  account reports and fiscal rollover presentation over `HistoryAt`; banking,
  stocks and the remaining game plugins; stadium placement, events, attendance and
  results. Each needs EN/JA controls, Save/protocol changes under the
  current-format-only policy and independently expected economic results.
- **P9:** final action map, manual and help chapters for city and economy, and
  the reachable colour-test workflow.
- **P10:** desktop city/economy imports, timer migration and required-pack
  diagnostics.
- **P11:** CITY-CAP-002, CITY-CAP-BUDGET, browser city capacity, the medium
  435 ms development-plus-heat minute, year rollover, long soak and the earlier
  P4, FLEET and STATION capacity findings. See [city capacity](web-parity-city-capacity.md).
