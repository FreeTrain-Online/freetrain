# P8-14 stock economy simulation, trends and economic events — 5 December 2026

The stock market now runs. Every mixed world whose profile carries the bundled stock
content (P8-13) opens a market on its first advanced minute. Its 01:00 major and 04:00
minor six-hourly updates progress the economy, business-type and company trends,
reprice every company, roll the daily and monthly candles, fire economic events and
settle the month-start company accounts. All draws come from the saved
`stock-economy`, `stock-effects` and `stock-tables` streams in source order. Seeded
traces of more than a year across April match an independent model update by update.
A save continues exactly, and a failed minute rolls back whole. Delivered at
domain/session scope. Trading is [P8-15](web-parity-economy-stock-trading.md); the market panel and any event news are P8-16.
Save 13 and protocol 16 are unchanged: the `stocks` state, codec and wire section
already existed since P8-03/P8-05.

## Source

Stable ExAV `883cf7d…/trunk`, `plugins/jp.co.tripod.chiname.financial.stockmarket/`:
`Economy`, `Trend`, `BusinessType`, `Company`, `StockData`, `StockPrice`,
`EventManager`, `EconomicalEvent`, `StockMarketConfig` and `StockCompanyModule`. The
P8-01 contract fixes the rules (ECON-D020 to D025); the P8-02 fixtures pin their
arithmetic. The port is `src/FreeTrain.Online.Simulation/StockEconomy.cs`.

| Source | Port |
| --- | --- |
| `Trend.randomGenerate`, `calcStepCount`, `progress`, `setGap`, `apply` | `StockEconomy.NewTrend`/`Progress`/`SetGap`/`ApplyLevel`. Steps are `(days·6)²/10` in Int32; acceleration is Int32 division before widening; the target is clamped to ±80,000 and the turning level re-aims at 0.3 attenuation; `setGap` assigns the target without re-aiming. |
| `Economy` constructor, `EventManager.onNewWorld`, `BusinessType`, `Company(node)`, `runEconomy` | `StockEconomy.Open`: the economy trend (Next2D(500), Next2D(500), velocity), eight event dates, each business type's trend (`amp·100000/2`, `cycle/2`); companies draw nothing, start at the 10,000 unit price and proper price, apply through the trends and `setParams(0, 5)`; then the first company accounts. |
| `Economy.setClockHandlers` | `StockEconomy.Create`: `StockMarketSchedule.Register`, major then minor. |
| `onMajorUpdate`/`onMinorUpdate` | `StockEconomy.Update` through `EconomyScheduler.Dispatch`. Major: every company's `onNewDay` candles, `EventManager.update`, then on day 1 `updateComAccounts`. Every update: economy trend, each business trend, each company trend plus its reprice. |
| `Company.updateStockPrice`, `StockData.currentPriceU`, `StockPrice.merge` | Proper price through the company, business and (by `exDependency`) economy trends; Int64 to Int32 narrowing wraps as in the source; the per-share price merges into today (`StockEconomy.Priced`). |
| `StockData.onNewDay` | `StockEconomy.NewDay`: today closes into daily[0] and monthly[0], a new candle opens at its end, the daily ring shifts, the monthly ring shifts on day 1. |
| `updateComAccounts`, `Company.calcScore`/`calcAccounting` | `StockEconomy.UpdateAccounts`: suppliers and type scores, real sales by branch (under/over-supplied), ECON-D024, benefit, investment and dividend, proper price `salesFuture/(100·total)`, then `setGap(price − previous, 15)`. |
| `EventManager.update`, `EconomicalEvent`, `SingleAction`/`RandomAction`, `SingleTarget`/`ArrayedTarget`/`RandomTarget`, `SingleEffect`/`RandomEffect`, `ForEachTable`/`BranchedTable` | `StockEconomy.FireEvents`/`Execute`/`Apply`. Day = elapsed minutes / day. For frequencies 1..7 whose date is due and that have events: `Next(count)` on `stock-economy`, execute the actions then follow events, next date `+= span + Next2D(span/2)`. A single effect enumerates its target first (a random target draws on `stock-tables` again for every effect), then draws `Next2D(100)·dispersion/100` on `stock-effects`. Branched tables draw `Next(weightTotal)` and walk branches in declaration order (ECON-D020); for-each tables draw `Next(count)`. |

Everything uses declaration (load) order. Content mapping is
`src/FreeTrain.Online.Content/StockMarketProfiles.cs`: `RailwayProfile.StockMarket` holds
the P8-13 catalog as typed rules content, validated once (span slots, trend steps,
unique ids, known rids, field/target applicability, target arrays and branch weights).
A one-element target list is a list of one; the rules treat it exactly as the source's
collapsed target.

## Activation and binding (ECON-D037)

ExAV creates the market with every world (`StockCompanyModule.onNewWorld`). Here the
economy lives on the mixed world, which may also be promoted from terrain or saved
before P8-14. **ECON-D037** (plan adaptation) therefore opens the market lazily:

- A mixed world whose profile carries stock content and has no market opens one on the
  frozen successor before its clock advances, in the same minute as development
  activation (CITY-D024). It draws creation on `stock-economy`, then registers the
  major and minor callbacks; the operation is `stockOpen`, one world revision.
  Restoring a save never opens one; a failed minute discards it with everything else.
- Event dates are seeded from the elapsed day + 1. At world start that equals the
  source's day-of-month seed (ECON-D023), so a world run from 08:00 opens exactly as
  ExAV opens it. A later opening would otherwise fire every slot on the first 01:00.
  A clock before the 08:00 game start (synthetic worlds only) seeds from day 1.
- A first delay that the source would make zero or negative (opened inside a slot hour
  after :00, or at :00) takes the next slot, six hours on (`StockMarketSchedule.FirstDelays`).
- The market must list exactly its world's business types and companies, in load order
  (`EconomyGraph.ValidateWorld`); a profile without stock content cannot hold one. The
  data is bound to the world through its `requiredPacks` catalog hash, so a save under
  different content is already refused at load.

**Drafts (owner decision, 5 December).** Market changes must not make a construction
draft stale. The opening and every update are world revisions (the wire's
`geometryRevision`), but every construction quote carries `expectedMinute`: the client's
`currentQuote` accepts a newer revision within the 720-minute window, and the server
re-reviews an issued quote against its affected-site fingerprint rather than the
revision. `QuoteValidityTests.Stock_market_opening_and_updates_do_not_stale_issued_quotes`
pins this for all nine quote kinds across the opening and the first minor and major
updates. The non-quote drafts that compared the exact revision now check their
affected site instead: platform properties accept an older (never future) geometry
revision and keep their platform, host and station revision checks
(`PlatformPropertiesTests.Unrelated_world_revisions_keep_a_properties_draft_but_never_a_future_one`);
junction rule, configure and cleanup edits accept an older revision and return
`staleRevision` once their junction is gone, since settings are keyed by location
(`Junction_drafts_survive_unrelated_revisions_and_stale_only_when_their_junction_is_gone`).
This also stops train movement, which advances the revision every other minute, from
staling them. Clean platform drafts still refresh on every revision. Stations revise
hourly on their own, which still stales a draft that names a host; that predates the
market.

`MixedSessionState` pre-binds the stock handlers for a world awaiting activation, since
the clock binds handlers at scheduling time. No new protocol or save field exists; the
catalog's stock status text stays "prepared; gameplay-unavailable" until the panels,
so the catalog hash is unchanged.

## Retained and recorded behavior

- **No load-time re-accounting.** ExAV's `StockCompanyModule.onNewWorld` also runs on
  every world load and ends with `Economy.runEconomy()`, so reopening a game recomputes
  proper prices and re-aims each company trend with `setGap` from the loaded price. The
  P8-03 state record said the price collapses until month start after a reload because
  `_properPriceU` is `[NonSerialized]`; the source instead re-accounts at load. The port
  keeps the proper price durable and does not re-account, so save/restart continuation
  is exact (the existing round-trip rule; the code comment is on `StockMarketCompany`).
- **ECON-D024** (owner-directed correction): a zero business-type score gives zero real
  sales and future share instead of throwing.
- **ECON-D022**: content whose trend steps would be zero is refused at import;
  `Next2DExt`/`initParams` stay unported.
- **No bookings and no news.** Updates book nothing (dividends are not paid in ExAV) and
  events produce no player-visible message; ECON-T008 requires an approved design first.
  P8-16 (ECON-D039) records each fired event's composed message as saved market news;
  draws and every other field are unchanged ([stock panels](web-parity-economy-stock-panels.md)).
- **Checked conversions.** A double-to-integer cast that would leave its range rejects
  the minute instead of saturating; unreachable with bundled content.
- **Share counts.** No bundled event changes `stocktotal`/`stockshare`, so the economy
  graph keeps rejecting counts that break `owned + inMarket ≤ total`.

## Independent seeded traces

[economy-stock-traces.json](parity/economy-stock-traces.json) records two seeds (0 and 7)
from world creation at Y1-04-01 08:00 to Y2-05-01 08:00: 396 days, 13 month starts
including Y2-04-01, and 3,160 updates each, with 404 and 395 events. Each day row hashes the
canonical integer vector after every update of that day (doubles as IEEE bits; economy
trend, event dates, each business, each company's fields, trend, today and both candle
rings). Month rows list prices and dividends after the 01:00 update. The final row holds
the full digest, event dates, prices, economy trend, sample counts and a digest of each
stream's generator state.

P8-16 re-authored the record for ECON-D040: the price log now opens at the opening price
instead of ExAV's zero candles. The model and production both changed, and only the
candle-bearing digests moved. Prices, dividends, events, trends and streams are as first
recorded ([stock panels](web-parity-economy-stock-panels.md)).

`scripts/economy-stock-traces.py --check` re-derives every trace from an independent
model. It imports no production, client or content-compiler code: it reuses the P8-02
oracle's source arithmetic and its hash-checked Shift_JIS data, interprets `events.xml`
itself and ports the seeded subtractive generator (unchecked Int32 throughout, as the
C# source) with the per-world stream seed derivation. The record is authored separately
and only compared.

## Verification

`StockEconomyTests` drives production code:

- every P8-02 `stockTrends` (14), `stockCreation` (2), `stockCompanies` (71),
  `stockAccounting` (6), `stockEffects` (7), `stockTables` (7), `stockEventFlows` (9),
  `stockEvents` seed/firing and `stockLog` case with its literal draws, recording each
  stream, bound and value;
- both seeded year traces through `EconomyScheduler.AdvanceOneMinute`, comparing every
  day digest, month start, final state and stream state;
- a live session from 08:00 that opens the market exactly as the seed-0 trace and
  follows it through its first day;
- save and reopen in mid-May continuing to past the June accounts byte-identically;
- a minute whose stock update draws and then fails, leaving save bytes, revision and
  clock unchanged, then matching the uninterrupted run;
- later activation (ECON-D037 delays and seed), content binding rejections and invalid
  profiles.

Updated tests: the P8-04 stock schedule test now runs the production consumer; the
economy state, persistence and bankruptcy fixtures hold a production market listing
the bundled content, and the "unavailable consumer" halt is driven by an injected
refusing consumer. The web fixtures `economy-v13.json*`,
`station-information-midnight-v13.json`, `city-heat-v13.json*` and `fixed-city-v13.json*`
were regenerated. Browser specs read queues through `withoutStocks`, or compare a
world as it was before the market opened with `withoutStockOpening` (the browser
counterpart of `StockQueue.WithoutOpening`). A reopened world now carries about 250 KB of
market state, so station-transport and P7-09 city-building now wait for it to reach
the page before their next step or pick.

## Publication size

A stock update republishes the whole `stocks` field (P8-05's `FieldPatch`): 71
companies with 63 candles each. The regenerated delta fixture's economy patch is about
236 KB of JSON, every three game hours. The wire bounds hold; reducing it (for example
publishing today's candle and price only) needs a protocol change and is left to P8-16
or P11 measurement.
