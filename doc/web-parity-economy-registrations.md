# Registered-contribution closure (P8-22)

**Delivered 6 December 2026 at bundled browser/portable scope.**

ExAV registers features through its plugin manifests and engine: menus, docking
windows, special structures, account genres, new-game and train-controller providers,
music, and code-read data files and settings. P8-22 closes every one of these
registrations. Each one now has either a runtime implementation in the port or a
named owner decision.

The closure record is [registered-contributions.json](parity/registered-contributions.json).
`scripts/reconcile-registered-contributions.py --check` checks it. It imports no
production code. With `--source-root` it also re-derives the manifests, settings and
booking call sites from the pinned archive (`883cf7d`, `trunk/`).

**Result.** No in-scope registered gameplay contribution lacks an implementation.
Every exception names its owner.

**Update, 15 December 2026.** Owner decision OWNER-BGM-2026-12-15 reversed the BGM
deferral. The three `bgm` contributions are now runtime, bound by the
[BGM delivery record](parity/bgm-delivery.json) (`scripts/reconcile-bgm-delivery.py`).
That record supersedes the P6 station record's `deferred-P2-audio` class for exactly
these three contributions. Each entry names the class it supersedes, and the check
rejects a supersession that the earlier record does not contain. The P6 record and
the acceptance evidence that pins it are unchanged. The tables below show the
current closure.

## Contributions: 483 of 483

The P0-03 action review assigns each of the 482 declared contributions and the one
generated child to one of 46 consumer routes. The closure resolves every
contribution in one of two ways:

- through the P5/P6/P7 or BGM delivery record that already binds it to runtime, or
- through this record's route closure. A few contributions have their own override.

| Closure | Contributions | Meaning |
| --- | ---: | --- |
| Runtime | 357 | Delivered implementation with production code and named witnesses |
| Support | 119 | Pictures, factories, palettes, loaders and car definitions that an owning runtime route consumes |
| Empty extension | 4 | Registered shells with zero bundled instances: road accessories, dummy cars, the generic null contribution and its generated child (P7-24, P7-12) |
| Owner-removed | 1 | The manual `trainController` |
| Owner-excluded | 2 | The debug window (`dockingContent`) and the A4 music factory (`bgmFactory`) |

The delivery records bind 342 contributions: the [city delivery](web-parity-city-delivery.md)
209, the [station delivery](web-parity-station-delivery.md) 96, the
[train delivery](web-parity-train-delivery.md) 34 and the [BGM delivery](parity/bgm-delivery.json) 3. This record binds the other 141.
They are the remaining support resources, and the P3 new-world, terrain and terrace
routes, the P4 poles and the P8 reports, subsidiaries, bank and stock routes. It also
binds the two exclusions. Where a delivery record names a contribution, its delivery
class must agree with this closure.

## Routes

All 46 consumer routes are closed. Each implemented route cites its slices, its
production files, its witnesses and its browser entries in `web/src/lib/game-ui.ts`.

| Routes | Closure | Delivered by |
| --- | --- | --- |
| new-world, terrain, terrain-two, terraces | Runtime | P3 (empty world and heightmap providers, corner, rectangle and repair, terraces) |
| rail, special-rail, speed-limits, poles, signals, rail-accessories | Runtime | P4 (normal and slope track, bridge, girder, tunnel, garage, speed limits, poles, signals, accessories) |
| train-trading, train-info, timetables, delegation, color-test | Runtime | P5 (purchase and resale, information, TAT and Simple controllers, groups, P5-25 colour test) |
| stations, station-info, music | Runtime | P6 (35 stations, station list and information, six departure bells); BGM-04 (the three bundled tracks) |
| direct-buildings, generic, half-voxel, land, roads, development-tuning, land-value | Runtime | P7 (catalog placement, 66 commercial and 55 variable buildings, half voxels, land and ground, roads, development settings, land value) |
| road-extensions | Empty extension | P7-24 |
| special-structures, stadium, reports, balance-sheet, subsidiaries, bank, stocks | Runtime | P3/P8-17 (special structures), P8-06–21 |
| save-session, clock, map, options, support | Runtime with assigned remainders | P1/P2 and later slices; see below |
| layout, resources | Support | Shell, panels and prepared content |
| manual | Owner-removed | OWNER-MANUAL-2026-11-07 |
| external-music, excluded-debug | Owner-excluded | OWNER-EXCLUSIONS-P0 |
| dummy-copy, profile, undo-redo | Source-only | P0-03 action review: no reachable registration |

The four named cases in the plan:

| Case | Disposition | Owner |
| --- | --- | --- |
| P9 colour test | Delivered by P5-25: Settings ▸ Color-test train settings, with world-local apply, previews and XML copy/export. Only the final action-map and help-chapter entries remain, and they are not gameplay. | P5-25 runtime; P9 for help |
| Debug window | `org.kohsuke.freetrain.tools.dbgwnd` docking content is excluded. Ordinary diagnostics stay in scope. | OWNER-EXCLUSIONS-P0 |
| Manual driving | The manual controller is removed. Its identity stays in the records, and commands, leases and controls are rejected. | OWNER-MANUAL-2026-11-07 (P5-17) |
| BGM | Delivered 15 December 2026: Settings ▸ Music plays the three bundled tracks as rendered recordings (FluidR3 GM, OPNA, and MuseScore General), with None (Silence) and a local volume. Departure bells are delivered. The 27 October deferral (OWNER-AUDIO-2026-10-27) is reversed. | OWNER-BGM-2026-12-15 ([audio policy](web-audio-policy.md), [BGM delivery](parity/bgm-delivery.json)) |

The four engine registrations are also closed. The Simple controller and group
delegation are runtime; delegation's historical import goes to P10. The A4 local
children and temporary user-file BGM are owner-excluded.

### Assigned remainders

None of these is a registered gameplay contribution. Each has a named owner.

| Remainder | Owner |
| --- | --- |
| Options: day/night following the clock (a local Night switch exists), message style and duration, bounding boxes, hiding trees, native surface allocation | P9 configuration and view work |
| Sound effects `train.wav`, `construction.wav` and `vehiclePurchase.wav` | P9 bundled audio |
| Final action map; help entries for the colour test | P9 |
| The game manual | P9-HELP, as a stand-alone website (OWNER-MANUAL-SITE-2026-12-06) |
| Historical saves, MRU, file drop, native window state; delegation import | P10 |

**Game manual (owner direction, 6 December 2026).** The future game manual is a
stand-alone website, not a static popup inside the game web app. It must work on
small screens, so that a game dialog can also load it in an iframe as another way to
read it. The in-game Help panel keeps its short hints until then.

## Options, settings and data files

**Options.** These are ExAV's ConfigDialog controls and the day/night toolbar.

| Option | Closure |
| --- | --- |
| Bankruptcy increment and message | Runtime (P8-08) |
| Station names, font, size and color | Runtime (P6-23) |
| Train names, font, size and color | Runtime (P5-25) |
| Electric poles | Runtime (P4-17) |
| Options menu, tabs and Cancel | Runtime (Settings panel) |
| Day/night mode, message style, bounding boxes, hide trees, surface allocation | Assigned to P9 |

**Manifest settings.** Each value is re-read from the pinned manifests.

| Setting | Source value | Port |
| --- | --- | --- |
| Bank `businessHour` | 9–17 | `BankCounter.OpenHour/CloseHour` |
| Bank `deposit`, `debt` | available, cancelable, repayable | `BankCounter` |
| Stock `businessHour` | 9–17 | `EconomyScheduler.OpenHour/CloseHour` |
| Stock `eventSpans` | 1,2,4,8,10,20,30 | `StockMarketProfile.EventSpans` |

**Data files.**
- The stock manifest's `<data>` entries are `typelist.xml`, `companies.xml` and
  `events.xml`, prepared by P8-13. `sample.xml` is commented out and never loaded.
- Code-read files: `CategoryTree.xml` (catalog, P7-12) and `mountainPalette.xml`
  (terrain palettes). `balanceSheet.html` is replaced by the computed sheet (P8-21),
  and `about.html` by the credits and license dialogs.
- The three effect sounds go to P9. Native window state and MRU files go to P10.

## Bookings: P4–P7 and the P5 resale

The record maps every production booking operation to its ExAV call site and that
site's genre. With `--source-root`, the checker finds all 43
`AccountGenre`/`AccountManager` booking calls outside the accounting classes and the
P8 plugins. Each one must belong to exactly one booking row or to the reviewed
unreachable list, and its genre must match.

| Genre | Operations (source call sites) |
| --- | --- |
| Rail | Normal, slope, bridge, girder, tunnel and garage build and removal; accessory completion; station and platform placement; daily station and platform operation; train purchase (`TrainTradingDialog`), **resale** (`Train.sell`), movement cost and fares (`Train.cs`) |
| Road | Road build and removal (`AbstractRoadContributionImpl`) |
| Subsidiaries | Land purchase and sale; ground cover, fences, forests and creeks (`LandBuilderContribution`, rice and vinyl builders); bulldozing; catalog structures; half-voxel creation; removal of accessories, stations and buildings (`PThreeDimStructure`, `VarHeightBuilding`, `HVStructure`) |

Some operations book nothing, as in the source: signals, poles, speed limits,
platform removal, passages, platform properties, clearing cover, adding or removing
one half, demolishing a slope entity and construction progress.

Two source branches are unreachable with bundled content:
- the railballast road style, which would book under Rail, because no bundled road
  declares it;
- `TwoDimStructure` removal, because the class is outside the selected projects
  (EXAV-UI-DEP-02).

The P8 operations stay with the [economy review](parity/economy-review.json).

### Witnesses

`RegisteredBookingTests` drives every booking family through `SessionHost`
commands only:

| Family | What it runs |
| --- | --- |
| Railway tools | Each tool on the world its own session tests use, built and then removed |
| Stations | A station and a slim platform over a day of service, then both removals |
| Ground | Land trade, fences, cover and its removal, rice, vinyl houses, a forest with bulldozing, a creek |
| City | The P7-29 commands-built mixed city, a P5 purchase and resale, three days of service, then removal of each completed catalog building and of a road stub |

The test checks each family three ways:
- Every journal entry books the genre of its operation's source row. Every row is
  witnessed by at least one real booking, and no free operation books anything.
- The sales report equals independent calendar sums over the journal in all six
  periods, for all five genres.
- The city world is fresh production output. Its committed copy
  (`web/tests/fixtures/registered-bookings-v14.json`, Y1-01-04 08:00) reports the
  record's sums. The checker computes those sums from the save, with each genre
  re-derived from the operation, never read from the save.

In that world, the Rail line for this fiscal year is ¥61,865,600 sales and
¥875,464,000 expenses. That covers 42 fares, the resale, 952 movement entries, two
purchase bookings, construction and 18 daily operating entries. Road is ¥9,600,000 and
Subsidiaries ¥92,500,000 of expenses.

The browser spec `registered-contributions.spec.ts` loads that world for an EN
desktop Owner and a JA narrow touch Observer. Both read the predicted Rail, Road and
Subsidiaries lines for today and this year. The tour then opens every panel and tool
named by an implemented route, for the Owner in EN at 1280 px and in JA at 390 px. The
city tool opens the building catalog beside the map. For the Observer the panels
open, Inspect works and the construction tools are disabled.

## Verification

| Check | Result |
| --- | --- |
| `reconcile-registered-contributions.py --check --source-root` | 483 contributions, 56 manifests, 482 declared, 43 booking sites |
| Python `test_registered_contributions` | 11 tests |
| .NET Release | 2,974/2,974, including the 4 new `RegisteredBookingTests` |
| Chromium, selected specs only (owner direction: no full run) | `registered-contributions.spec.ts` 1/1 (23 s); `account-summary`, `building-catalog` and `mixed-city` 8/8; smoke 18/18 |

There is no production, protocol, save or content change: protocol 17 and Save 14
are unchanged. The test project only makes the P7-29 mixed city's constructed save
visible to the new test. No native, optional-suite or P8-exit credit is claimed.
