# P8 economy handoff to P9, P10 and P11 — 6 December 2026

This consuming contract accompanies [P8 acceptance](web-parity-p8-acceptance.md).
The current contract is Save 14/protocol 17 with bundled catalog `0d444d7e…aa65f86f`.
Every interface below runs in production with real accounts, real instruments,
a real market and real stadiums. Later phases consume these interfaces as they
are. They must not replace them with test adapters, fixture supply or invented
economics. Changing a rule listed here needs its own owner decision, recorded
beside the [contract](web-parity-economy-contract.md).

## P9 action map and help

### Economy destinations

Every destination is registered in [game-ui.ts](../web/src/lib/game-ui.ts). The
panels appear in the **Game** menu in registry order. Each one opens in the shared
`PanelFrame`: Escape or Close, focus returned to the launcher, narrow layout. No
panel pauses shared time. The labels below are the current EN/JA UI keys.

| Destination | Registry id → component | EN / JA label | Availability | Operation / source |
| --- | --- | --- | --- | --- |
| Sales report | `accounts` → `AccountSummary.svelte` | Sales report / 売上レポート | live, read-only | `reports` (P8-06); `/api/economy/accounts` |
| Daily and monthly histories | Launched from the sales report | (history keys) | live, read-only | `histories` (P8-07); `/api/economy/account-history` |
| Balance sheet | `balance` → `BalanceSheet.svelte` | Balance sheet / バランスシート | live, read-only | `balance-sheet` (P8-21, adaptation); `/api/economy/balance-sheet` |
| Subsidiary trading | `market` → `SubsidiaryMarket.svelte` | Subsidiary trading / 子会社売買 | live; Buy/Sell need a mutating role | `subsidiary-market` (P8-10); `tradeSubsidiary`; `/api/economy/subsidiary-market` |
| Bank counter | `bank` → `BankCounter.svelte` | Bank counter / 銀行窓口 | live; transactions need a mutating role | `bank` (P8-12); `borrowBank`, `repayBank`, `depositBank`, `cancelDeposit` under the `bank` quote |
| Loans and deposits | `bankbook` → `Bankbook.svelte` | Loans and deposits / 借入金・預金一覧 | live, read-only; opens the counter | `bank` (P8-12) |
| Stock market | `shares` → `StockMarket.svelte` | Stock market / 株式市場 | live; trades need a mutating role, market open | `stocks` (P8-16); `tradeStock` under the `company` quote |
| Stock holdings | `holdings` → `StockHoldings.svelte` | Stock holdings / 保有株式一覧 | live, read-only; opens the market | `stocks` (P8-16) |
| Soccer stadium tool | `stadium` tool, shortcut **K** → `StadiumControls.svelte` | Soccer stadium / サッカースタジアム | mutation | `stadium` (P8-17); `editFixedCity` |
| Stadium properties | Inspect panel on a stadium → `StadiumProperties.svelte` | Stadium properties / スタジアムのプロパティ | live; rename, reinforce and PR need a mutating role | `stadium` (P8-19); `renameStadium`, reviewed quote |
| Bankruptcy | Settings ▸ Bankruptcy → `BankruptcySettings.svelte` | Bankruptcy / 破産 | increment Owner-only; message preference per browser | `bankruptcy` (P8-08); `configureBankruptcy` |
| Development settings | `development` (P7-28) | — | Owner | City, listed for completeness |

The bank and stock market also have per-control registry entries
(`bank-*`, `bankbook-*`, `shares-*`, `holdings-*`, `market-*`), each marked
`local` or `mutation`. P9's final action map should take these entries as its rows.
It should not re-derive them from the desktop menus. All 325 source controls
already bind to these destinations in [the delivery bindings](parity/economy-delivery.json).

### What P9 still owns in the economy

- **Final action map.** Add the destinations above to the closing action map with
  their MAN/DEV links (MAN-M02/M05, MAN-W10, MAN-A10/A13/A20, MAN-E04/E09/E16;
  DEV-A05/A06, DEV-P15/P16). DEV-P42 and DEV-D06 stay excluded proposals.
- **Menu icons.** `bank_icon.bmp` and `SEC_icon.bmp` are converted content assets
  that no surface draws. The Game menu uses its shared window icon. Draw them, or
  record why not.
- **Options and view** (the 34 `options-boundary` controls): day/night following
  the clock (a local Night switch exists), message style and duration, bounding
  boxes, hiding trees, surface allocation. The bankruptcy tab is already runtime.
- **Bundled audio:** `train.wav`, `construction.wav` and `vehiclePurchase.wav`.
  BGM stays deferred (OWNER-AUDIO-2026-10-27).
- **Help panel.** The in-game Help panel has no economy section today. Economy
  help lives inside each panel (`accountSummaryHelp`, `accountHistoryHelp`,
  `marketHelp`, `bankHelp`, `bankbookHelp`, `sharesHelp`,
  `sharesHoldingsHelp`, `stadiumHelp`, `stadiumRemoveHelp`, `stadiumNamesHelp`,
  `bankruptcyIncrementHelp`, `bankruptcyMessageHelp`, plus the Observer hints).
  Keep these in-panel hints. (The balance sheet's was moved to the manual on
  27 December 2026.) P9-HELP-04 replaces the Help panel with the manual
  dialog.
- **Cosmetic:** the P7 EN inspector "Owner" label still wraps.

### Help-chapter facts (city/economy chapter)

These are the rules the delivered game follows. The manual should state them in
player terms and link to the matching panel. Amounts are raw yen, as displayed
(ECON-D032). Where the port corrects ExAV, the manual describes the port and may
note the difference.

| Topic | Facts | Source of truth |
| --- | --- | --- |
| Account categories | Five, shown as Railway/鉄道, Bus/バス, Subsidiaries/子会社, Others/その他 and Soccer team/サッカーチーム (source genres RailService, RoadService, Subsidiaries, Others, SoccerTeam). Road construction books under the source RoadService genre, which the source labels バス; the manual should explain that, not rename the category. Every payment books under one of them. Balance = sales − expenditures and can be negative. | [Report](web-parity-economy-report.md), ECON-D001–D003 |
| Report periods | Today, yesterday, this month, last month, this year, last year. Days and months roll over at midnight. The fiscal year starts on April 1. The histories show 30 closed days and 12 closed months, as Sales, Expenditures or Balance. The category choice and order are a per-browser setting. | [Report](web-parity-economy-report.md), [histories](web-parity-economy-history.md), ECON-D004 |
| Bankruptcy | If a payment would leave funds below zero, funds are topped up by the world's increment: 10,000,000,000, 100,000,000,000 or 1,000,000,000,000. Only the Owner changes it. Each top-up shows one dismissible notice; whether to show it is a per-browser setting. Money never exceeds the Int64 range (ECON-D033). | [Bankruptcy](web-parity-economy-bankruptcy.md), ECON-D006 |
| Balance sheet | Assets: funds, bank deposits (running total), stocks at the current price, owned subsidiaries at market price, owned land at its sale value, and trains at resale value. Liabilities: bank loans (running total). Read-only. This replaces ExAV's static sample page. | [Balance sheet](web-parity-economy-balance-sheet.md), ECON-D007/D041/D042 |
| Subsidiaries | A completed city building is repriced every 14–28 days to its current valuation. Unowned companies may be listed for sale at repricing. Buying one protects the site from automatic development; selling removes that protection. | [Subsidiary market](web-parity-economy-subsidiaries.md), ECON-D008–D010 |
| Bank | Open weekdays 09:00–17:00; transactions are checked at the moment they run. Loans and fixed deposits run 1, 3 or 5 years at the source rates. The borrowing limit is 5,000,000,000 minus current debt. A warning goes to every player 30 days before a loan falls due. A deposit can be cancelled now (it earns less) or at maturity; at maturity, an uncancelled deposit renews. | [Bank](web-parity-economy-bank.md), [counter](web-parity-economy-bank-counter.md), ECON-D011–D017, D035/D036 |
| Stock market | 71 companies in 39 business types. Prices update every six hours. Economic events move business types. Trading is allowed only while the market is open, weekdays 09:00–17:00. Shares trade in units of 100. Each trade pays a 1% commission and moves the price. The market news keeps the newest 16 events; an event naming a company you hold, or the whole economy, shows a notice to every player. | [Simulation](web-parity-economy-stock-simulation.md), [trading](web-parity-economy-stock-trading.md), [panels](web-parity-economy-stock-panels.md), ECON-D018–D025, D037–D040 |
| Soccer stadium | A 10 × 6 site on level ground. Nothing is charged until construction completes; completion books 330,000,000 under Soccer team. Removal books 30,000,000 under Subsidiaries. Games follow a season schedule; attendance depends on strength and popularity. Reinforce and PR cost 10,000,000 each. The stadium and team names are shared. After a game, the crowd leaves through stations within reach, and trains carry them for fares. | [Construction](web-parity-economy-stadium-construction.md), [seasons](web-parity-economy-season.md), [properties](web-parity-economy-stadium-properties.md), [service](web-parity-economy-stadium-service.md), ECON-D026–D029, D034, F006 |
| Multiplayer | Observers can view every economy panel but cannot trade. Every transaction is reviewed and then confirmed. If the price, hours or holdings change before it runs, it is refused as stale and needs a fresh review. | [Regression](web-parity-economy-regression.md), ECON-D031 |
| Saves | Accounts, instruments, market, news and stadiums are saved with the world and continue exactly after reopen or recovery. | [Continuation](web-parity-economy-continuation.md) |

The manual is a stand-alone website (OWNER-MANUAL-SITE-2026-12-06; P9-HELP-03–05).
Deep links from the in-game dialog should target these panels' sections.

## P10 desktop economy import

Save 14 accepts only its own format. No historical desktop world is imported
today. A P10 importer must map the following source state explicitly, as data. It
must not activate save-supplied methods or CLR types. Facts are from the
[persistence rules](web-parity-persistence.md#stable-exav-state-and-reconstruction-differences).
The right-hand column states what must be mapped. Where it suggests how to treat a
source defect in an old file (dropping, recomputing, sorting), that is a proposal.
P10 records its own decision, with the owner where the ECON-POLICY-001 rules
require one.

| Source state | Port target and required mapping |
| --- | --- |
| `World.otherObjects` roots: account-genre histories, subsidiaries (`SubsidiaryMarket.BUY`/`SELL`), `BankModule`, the stock company module, `Economy` | `EconomyState` and `ConstructionAccounts` (`EconomyWire`, Save 14). Each recognized root maps to a typed section. An unknown reachable entry blocks conversion rather than disappearing. |
| Accounting repair callbacks: `Recorder.OnDeserializedMethod` (null 32-day/13-month arrays) and the outer history callback (five missing summary wrappers) | Convert their outcomes to explicit data: zero arrays and the five wrappers. Never run them. The port's lazy rollover then continues from `HistoryAt`. |
| `Economy._random`, saved under `otherObjects[key+"rand"]` | The saved `stock-economy` stream. `SingleEffect.rand` and `RandomTable.rand` are unsaved statics in the source. `stock-effects` and `stock-tables` need a recorded seeding rule on import, which is an owner decision. |
| Bank, stock and stadium timer handles (`registerRepeated` delegates, `FloatingAsset` due one-shots) | Typed FIFO callbacks (ECON-D030). Preserve the due time, equal-time order and interval. Do not register a timer twice. A closed instrument whose source due one-shot is still queued (ECON-D036) is dropped, with a report line. A loan's warning flag starts `canceled` in the source (ECON-D016): create the warning if the loan is still more than 30 days from due. |
| Bank totals | `_totalDebt`/`_totalDeposit` may carry the source errors (ECON-D011/D035). Recompute from the instruments and report any difference. Do not import a negative or stale total silently. |
| Stock price logs | Zero-initialized slots (ECON-F005) are kept as historical values. ECON-D040 applies only at creation. |
| Stadium fixtures | A December-built stadium's list may be out of date order (ECON-D034). Sort it by date on import and report it. |
| Subsidiary prices | Accumulated `price +=` values (CITY-D015, corrected by ECON-D010) are imported as stored. The next repricing assigns the current valuation. |
| Train purchase times: `boughtThisTrain` is a nullable `Time` | A null purchase time gives no resale payment and a 0 Trains line on the balance sheet (ECON-D042). Never invent a purchase date. |
| Delegation controller, MRU, native window state, temporary BGM files | Delegation import is P10. MRU and window state are native presentation. A temporary BGM file gets a precise excluded-media diagnostic. |

Required-pack identity and missing-pack diagnostics apply to the stock market's
prepared `stockMarket` section and to the stadium contribution, as to any pack.

## P11 capacity and soak

P8-26 measured the small scene and 15 loaded medium days. The rest was not run.
Every miss below belongs to P11-PERF. No budget was met or revised in P8.

| Item | State |
| --- | --- |
| ECON-CAP-001 | Per-minute cost grows linearly with open instruments: about 5 µs per instrument per minute. |
| ECON-CAP-002 | Due bursts are linear and miss the 400 ms budget above about 150 instruments sharing a minute (2 ms each on medium, 4.5 ms on small). |
| ECON-CAP-003 | Loaded medium minute classes sit at or over 400 ms: midnight 372 ms, hourly up to 439 ms, one 911 ms. The unloaded medium midnight already reached 435 ms (P7-32). |
| ECON-CAP-004 | Save and packet sizes are inside budget where measured. A year of growth and 8,192 instruments on medium are unmeasured. |
| ECON-CAP-NOTRUN | The 90-day run and April rollover; subsidiary purchases; game days with many stations in reach (the P8-20 uncapped-crowd question); medium twin continuation; medium 8,192 instruments and loan due; `economy-capacity.spec.ts` (written but never run). The probe covers all of these: `TerrainTransportProbe --economy-capacity medium <dir>` takes about 3 hours. |
| Stock projection | The whole `stocks` field (about 200–240 KB) is republished every three game hours. A smaller live projection needs a protocol change. |
| Year-scale soak | No economy run longer than about 100 days in the integrated city. The year of bank timers runs on a lighter world. |
| Release | The two-architecture image comparison predates the frontend's Deno 2.9.8 bump and was not rerun. |

Earlier misses stay open with P11: P4-CAP-001/002, FLEET-CAP-001/002,
STATION-CAP-001/002/004, CITY-CAP-002/BUDGET and browser city capacity.

**Probe correction (P8-28).** The P8-26 small instrument-scale rows were
mislabelled by a fill-loop counter bug. The rows labelled 128, 512, 2,048 and
8,192 instruments held 32, 416, 1,952 and 8,096. The "8,193rd instrument admitted" observation
was really the 8,097th instrument. The loop is fixed, and
`EconomyCapacityTests.BankAssetLimitRefusesTheNextInstrument` proves that the
8,193rd instrument is refused. A P11 rerun of the small scale gets correct labels.
