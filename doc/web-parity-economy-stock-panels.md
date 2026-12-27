# P8-16 stock market and holdings browser workflows — 5 December 2026

P8-16 adds the panels for ExAV's stock market. **Stock market** (株式市場) lists every
company and charts it, and you buy and sell from it. **Stock holdings**
(保有株式一覧) lists what you hold. Market news shows the economic events that ExAV
only wrote to its Debug output; the Stock market panel lists it, and since 9 December each new
entry also appears in the news ticker (OWNER-MARKET-NEWS-TICKER-2026-12-09). The rules are [P8-14](web-parity-economy-stock-simulation.md)
and [P8-15](web-parity-economy-stock-trading.md). This slice adds three owner decisions:

- **ECON-D038:** trades are admitted only while the market is open.
- **ECON-D039:** the market news design.
- **ECON-D040:** the price log opens at the opening price, not at 0 (settles
  finding ECON-F005).

The owner also settled **ECON-F004**: a purchase above the MAX stays refused.

Delivered at bundled browser/portable scope. Saves move to **Save 14** and the wire
to **protocol 17**: the news log is saved with the world.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`plugins/jp.co.tripod.chiname.financial.stockmarket/` (`StockMarketForm`,
`StocksWindow`, `StocksListHelper`, `TimeVariedChart`, `EventManager`,
`EconomicalEvent`).

## Owner decisions (5 December 2026)

| Decision | Status | ExAV behavior | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D038 | **Correction** of ECON-D018 (owner-directed) | `StockMarketForm` trades at any game time. `StocksWindow.tl_status` shows 営業中/時間外/休日 only as a label. | A trade is admitted only while `StockMarketSchedule.Status` is Open: weekdays, 09:00 ≤ hour < 17:00, the bundled `businessHour`, as the bank counter is gated. A closed or holiday trade is refused as `operationUnavailable` and books nothing. The `company` quote's reason is `operationUnavailable` outside hours. The quote fingerprint commits to that reason, so a review held across 17:00 is `staleRevision`. `StockMarketSchedule.NextOpening` gives the next weekday 09:00. Code comments: `StockTrading.Trade`, `StockMarketSchedule.Status`. |
| ECON-D039 | Plan adaptation (owner-approved news design, ECON-T008) | `EventManager.update` executes each fired event and writes `getLatestEventMessage()` to Debug output only. The message is each action's description, with `%target%` replaced by `Target.getTargetNames()`. | The newest 16 fired events are saved with the world, oldest first. Each entry has a sequence (+1 per recorded event), the game minute, the event id and one line per executed action that has a description. A line keeps the description key and its target names as tokens: economy, a business type or company by id, or the と/など connectors. Every browser renders the text in its own locale. The Stock market panel's Market news page lists the news newest first, with the date; a company name opens that company. Every new entry also enters the news ticker with its game time (OWNER-MARKET-NEWS-TICKER-2026-12-09). An event that names a held company or the whole economy is one non-blocking, dismissible notice in the shared Notices area on every peer. A world first seen (join, reload, reopen, replacement) is history, not news. Code comments: `StockNews` (EconomyState), `Market.Report` and `Names` (StockEconomy). |
| ECON-F004 (settled) | Owner decision | `NumberEditEx` does not clamp typed digits to the MAX, and `StockData.buy` checks no cash. | Unchanged from P8-15. The editor clamps typed units to the MAX, or to the units held for a sale, with a message. The server refuses anything above the MAX. |

`%target%` names follow the source exactly. A single target names its object: the
economy is 経済/Economy. An array names its first element (1), "first と second" (2),
or "first など" (3 or more). A random target names its latest selection. Random
targets draw again for every effect, so for s008/s009 the named company is the one the
second (random) effect drew. s004/s005 have three actions, but only the first has a
description, so only its target is named. Two ExAV quirks are not reproduced. An
action whose effects never enumerate its random target would repeat an earlier
firing's names, because ExAV keeps the selection on the shared definition object.
The port names nothing there; no bundled action can reach that case. ExAV also tries
to trim the joined message's trailing newline but discards the result; lines are kept
separate here.

## Panels

Since 27 December 2026 (owner direction) both windows follow the source windows' layout in the
port's own style. By the same direction they are pages of one **Stock market** panel
(`StockPanels.svelte`), in the way Trains holds its pages: Stock market, Stock holdings and
Market news. View → Stock holdings opens its page, and View → Stock market opens the first page
(or closes the panel from it). A company chosen with Trading counter or in the news opens on the
Stock market page. Every page stays mounted, so typed units, sorting and selections survive a
look at another page. The panel is 960 px wide so that every list column fits without scrolling sideways.
On a phone the parts stack and the list scrolls sideways.

Both lists are one component (`StockTable.svelte`, `StocksListHelper`): flat, in company ID
order, and the whole row selects. A heading sorts text ascending and numbers descending, as
`onColumnClick` does. The browser adds two things: the same heading again reverses the order, and
values that differ by less than one (yields, dividends) sort too, which the source's `int` cast
prevents.

**Stock market** (`StockMarket.svelte`):

- **Header.** The status (営業中 Open / 時間外 Closed / 休日 Holiday) and, when closed, the
  next opening with the time remaining. No separate message repeats this. The source form has neither; ECON-D038 needs them.
- **Company list** (top). The source columns in order: 銘柄, 業種, 現在株価 (per share), 前日比,
  市場株数, 発行株数, 配当利回, １株配当 and 保有株数. Until 27 December the list was grouped
  by business type and left out 発行株数 and １株配当.
- **Chart** (lower left). The selected company's prices, or an empty grid before a selection.
- **Logo** (`pictureBox1`). The securities bitmap under the chart, moved here from the View menu.
- **Trade tabs** (lower right). 購入 shows units held and funds; 売却 shows units held and
  購入額／株. The units editor is `NumberEditEx`: MAX (`calcBuyableStocks` with the current
  funds, or the units held), 0, and buttons that add or take away 10,000, 1,000, 100, 10 or 1
  within 0 and the MAX. The source labels all ten + or −; the port writes the amounts. Below
  are 手数料 and 支払 or 利益／株, 手数料 and 収入, live as you type, and the button.
- **Trading.** Buy and Sell review the server's `company` quote and show units, price
  per share, price per 100 shares, commission and total before Confirm. The review takes the
  chart's place. Escape and Cancel book nothing. Results and refusals show beside the button.
- **Stale reviews.** A review goes stale when the published price differs from the
  quoted one (a peer trade or the three-hourly update), when the market closes, or
  when the quote expires. The server refuses the held quote too.

**Market news** (`StockNews.svelte`): the saved news, newest first. A company name opens that
company on the Stock market page.

**Stock holdings** (`StockHoldings.svelte`): the market status and 取引窓口 (Trading counter) at
the upper right, then the source columns: 銘柄, 業種, 現在株価, 前日比, 購入価格(平均), 配当利回,
１株配当, 保有株数, 資産評価額. Two columns are added, book cost (`moneySpent`) and gain (market
value − book cost), with totals. Selecting a holding charts it; without a selection or any
holding the list and grid are empty, as in the source. 取引窓口 opens Stock market on that
company. The source puts the chart beside the list; here it is under it, because eleven columns
need the full width.

**Chart** (`StockChart.svelte`), as `TimeVariedChart` with its 日足/月足 switch under the plot:

- The plot has `PlotArea`'s grid with three major steps each way and the 30/20/10/0
  periods-ago axis. A period that rose is an outline and one that fell is filled, as `drawData`
  draws them; blue and red are the port's.
- The value axis fits the drawn candles. The source's starts at 0 (`adjustScale`), which
  flattens small movements.
- Slot 0 is the current day or month merged with today's candle, as in
  `StockData[scale, 0]`. The periods before the market existed hold its opening price
  (ECON-D040) and draw flat; an all-zero slot is never drawn.
- Bounded: at most the 31 ring slots, a fixed drawn height, and a padded value axis.
- Accessible: one labelled SVG image with a text summary (periods, first and last
  price, high, low), and a disclosure table with each period's open, high, low and
  close.

The arithmetic is ported to TypeScript in `lib/stock-market.ts`:

- `Commission`, `BuyTotal`, `SellTotal`, `BuyableUnits`, `AverageCost`, `Assessed`
  and `BenefitPerUnit`, in BigInt.
- The source getters: per-share values truncated, `priceChange` = today's close −
  `daily[1]`'s close, `dividendRatio` = dividend / unit price. On the market's first
  day `daily[1]` is a pre-market slot holding the opening price (ECON-D040).

All are checked against the P8-02 `stockTrades` and `stockCompanies` fixtures.

**ECON-D040** (owner-directed correction under ECON-POLICY-001; settles finding
ECON-F005; amends ECON-D025 at creation only). ExAV creates every log slot and today's
candle as `StockPrice(0)`. The market's first day therefore opens at 0, and so does the
first month, until it scrolls out of the 31-month ring: their candles reach down to 0,
and the first day's 前日比 is the whole price. The owner ruled this a bug: every price
slot opens at the previous value. Each later slot already did (`onNewDay` opens at
today's close), so only creation changes:

- When the market is created (`StockEconomy.Open`), `Company.OpenLog` sets today and
  all 31 daily and 31 monthly slots to the opening per-share price. It runs after
  `runEconomy`, so the log never shows the 10,000 initializer price.
- The owner chose to fill the pre-market slots too, so a new market's chart shows the
  past 31 days and months flat at the opening price, not empty. The first day's
  `priceChange` is then against the opening price with the source formula unchanged.
- Candle arithmetic and rollovers are unchanged (ECON-D025). The P8-02 `stockLog`
  source fixtures still drive the primitives from zero candles and pass unchanged.
- The independent model (`scripts/economy-stock-traces.py`) makes the same change and
  the record was re-authored (`tmp/p8-16-d040-build-traces.py`, decisions + ECON-D040).
  For seeds 0 and 7, every price, dividend, event, trend and random stream is identical
  to the previous record. Only the candle-bearing digests changed.
- Save 14 had not been released, so the format is unchanged. The regenerated
  browser fixtures (`stock-market-v14.json` and its night/expected files,
  `economy-v14.json` and its publications, `station-information-midnight-v14.json`)
  differ only in stock candle leaves.

## Wire and save

**Save 14 / protocol 17.**

- `StockMarket` gains the required `news`: at most 16 `StockNews` entries, each with
  `sequence`, `minute`, `event` and 1–64 `lines`. A line has a `key` and up to 64
  `names`, each `{kind: economy|business|company|and|others, id}`.
- The codec (`EconomyWire`), the graph validation (sequence and minute order, at most
  16, kinds and ids) and the world check (events, business types and companies of
  the world's content) admit only consistent logs. The browser's `validEconomy` checks
  the same in each publication, plus minutes not after the clock.
- A stock update already republished the whole `stocks` field, so deltas need no new
  member.
- Save 13 files move to `prototype/protocol/historical/save-v13/` and are refused as
  `incompatibleSave`. Fixtures were migrated by rewriting `saveVersion` and adding an
  empty `news` after each `minorCallback` (`tmp/p8-16-migrate-saves.py`). Every
  regenerated fixture is byte-identical to its migrated file.
- Protocol 16 clients get HTTP 426.

**Re-pinned saves.** The P7 city construction guard (P7-29 milestones and the
continuation branch), the P7-32 capacity checkpoints and the 18 backend benchmark
hashes were re-pinned for Save 14. In a disposable diagnostic copy of `SaveCodec`,
`saveVersion` was rewritten to 13 and the news log removed on write (an empty log
restored on read). With that, all 13 pin tests reproduced every previous value
exactly (`tmp/p8-16-pins-legacy.log`). The news log changes no other state.

ECON-D040 re-pinned them twice, 114 distinct hashes each time:

1. First, opening only today and the current slots: with the `OpenLog` call disabled,
   all 13 pin tests reproduced every Save 14 value (`tmp/p8-16-d040-pins-legacy.log`,
   mapping `tmp/p8-16-d040-pin-mapping.txt`).
2. Then filling the pre-market slots: with only that fill disabled, all 13 reproduced
   step 1's values (`tmp/p8-16-d040b-pins-legacy.log`, mapping
   `tmp/p8-16-d040b-pin-mapping.txt`).

Each time, the new values were taken from the corrected run by label and minute
(`tmp/p8-16-d040[b]-repin.py`).

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
cd web && deno task check && deno task test && deno task test:browser:run stock-market.spec.ts
python3 scripts/check-stock-market-content.py --check
python3 scripts/economy-stock-traces.py --check
```

- **`StockEconomyTests` (news).**
  - All 9 P8-02 `stockEventFlows` compose exactly one line with the expected key and
    name; the s008/s009 name is the second draw.
  - Synthetic arrays join with と/など; a random branch names its latest selection; a
    described follow event's line follows.
  - Through the production scheduler, both independent year traces (seeds 0 and 7)
    give news equal to the model's fired events: same events in order, at that day's
    01:00, sequence = cumulative count, the newest 16 at the end.
  - The ring holds 16; the wire round-trips; the graph rejects nine forged logs.
- **ECON-D040.** Every bundled company opens with today and all 62 slots at its
  opening per-share price. The re-authored year traces match the production scheduler
  for seeds 0 and 7. In web unit, the first day's `priceChange` is against a pre-market
  slot holding the opening price.
  Results: .NET 2,938/2,938, web check 0 errors, web unit 560 + 2, Python 329 run
  (one existing skip), traces and content checks pass. Chromium, selected specs that
  load the regenerated fixtures (`stock-market`, `account-summary`, `bankruptcy`,
  `station-information`): 5/5 (`tmp/p8-16-d040b-*.log`).
- **`StockTradingTests` (gate).** ECON-D038 at Saturday, Monday 08:59, 17:00, 21:59
  and Sunday is refused, with no booking. 09:00, 16:59 and Friday 16:59 are admitted.
  `NextOpening` is checked. The session journey runs at Monday 12:59: the 13:00
  update stales a quote, a review held across 17:00 is `staleRevision`, and a closed
  quote and trade are `operationUnavailable` with no change. SCN-029 runs at Monday
  10:00, and a Saturday quote and trade are refused.
- **`StockMarketWindowTests`.** The committed browser fixtures
  (`stock-market-v14.json`, `.night.json`, `.expected.json`, `FREETRAIN_STOCK_OUTPUT`).
  The open world closes after two Steps. In the night world, one Step fires news that
  names the held company.
- **Web unit (`stock-market.test.ts`, 10).** P8-02 trade and MAX fixtures; holdings
  values; list order and sorting; unit steps; hours; chart merge, bounds and slot dates; EN/JA news text and
  joins; the notice tracker; review staleness; strict news admission.
- **Chromium (`stock-market.spec.ts`).** EN desktop Owner, JA narrow touch Operator
  and EN Observer:
  - holdings with exact columns and totals, and 取引窓口 opening the market on the
    selection;
  - the list in ID order with the source columns, sorted by price both ways, whole-row
    selection, the chart and trade tabs side by side under the list, and the logo;
  - the unit steps, MAX and 0;
  - chart (monthly and table) and news on every peer, with no sideways scrolling
    of either table on the EN desktop;
  - Observer UI and `notAuthorized`;
  - an EN 5-unit buy with fee and total before Confirm, whose price impact stales the
    JA Operator's MAX review, with the held quote refused as `staleRevision`;
  - a sale clamped to the units held, and an unclamped `operationUnavailable`;
  - a JA sale with average, gain per share, fee and income;
  - Escape and Cancel booking nothing;
  - the 17:00 close withdrawing a review, with the next opening on every peer and a
    server refusal;
  - checkpoint restart reopening exactly;
  - the night world: a quiet join, then one Step whose news names the held company:
    one notice per peer in EN/JA, the newest event as each peer's news ticker line,
    local dismissal, the news link selecting the company, and no repeat after a reload.

## Handoff

- P8-21's balance sheet values securities at `StockTrading.Assessed` (ECON-D007).
- P11 owns the smaller live projection for stock updates. The whole `stocks` field
  (about 200–240 KB) is still republished every three hours.
- ECON-F005 is settled as ECON-D040.
