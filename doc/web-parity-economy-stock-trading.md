# P8-15 stock trading domain — 5 December 2026

P8-15 ports ExAV's share trading as game rules and one authoritative command. You
buy and sell listed companies in trading units of 100 shares (百株) at the current
unit price. Each trade pays a 1% truncated commission, moves the price by the
traded share of the company, keeps the average book cost and books under Others. The
market itself (trends, six-hourly updates, events, month-start accounts) is
[P8-14](web-parity-economy-stock-simulation.md). The market and holdings panels, and
any event news, are P8-16. Delivered at domain/session scope.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`plugins/jp.co.tripod.chiname.financial.stockmarket/` (`StockData`,
`StockCompanyModule`, `StockMarketForm`, `NumberEditEx`). The P8-01 contract fixes the
rules (ECON-D018, D019, D025); the P8-02 `stockTrades` and `stockCompanies` fixtures
pin their arithmetic.

The wire stays **protocol 16** and saves stay **Save 13**. One command, `tradeStock`,
is added to protocol 16, as P8-09 added `tradeSubsidiary`. The `company` quote subject,
the `stocks` state (`owned`, `inMarket`, `moneySpent`) and its codec already existed
since P8-03/P8-05. Snapshot, delta and save shapes do not change.

## Source and port

The port is `src/FreeTrain.Online.Simulation/StockTrading.cs`.

| Source | Port |
| --- | --- |
| `StockData.buy`: clamp to `numInMarket`, refuse `amount <= 0`, commission, `manager.spend(amount*price + c, OTHERS)`, `moneySpend += v`, own/float counts, `currentPriceU += _currentPriceU*amount/numTotal` | `StockTrading.Buy`. The price setter merges the new per-share price into today's candle (`StockEconomy.Priced`). Ownership is `New` when nothing was held, else `Update`. |
| `StockData.sell`: clamp to `numOwn`, refuse `amount <= 0`, `manager.earn(amount*price − c, OTHERS)`, `prev = averageBoughtPriceU`, counts, `currentPriceU -= _currentPriceU*amount/numTotal`, `moneySpend = prev*_numOwn` | `StockTrading.Sell`. A sale never changes the average cost; selling every unit leaves no book cost. Ownership is `Lost` when nothing is left, else `Update`. |
| `StockCompanyModule.calcCommition` | `Commission`: `price*n/100`, truncated. |
| `StockMarketForm.totalExpense` / `totalIncom` | `BuyTotal` / `SellTotal`. |
| `StockCompanyModule.calcBuyableStocks` (the editor's MAX) | `BuyableUnits`: `cash*99/price/100`, capped by the float; 0 at price 0. |
| `StockData.averageBoughtPriceU`, `assessedAmount`, `benefitPerUnit` | `AverageCost`, `Assessed`, `BenefitPerUnit` (price − average − one unit's commission). |
| `StockMarketForm.btnBuy_Click` / `btnSell_Click` through `StockCompanyModule.buy` / `sell` | `StockTrading.Trade`: one Others entry with its own bankruptcy rescues, one world revision (`stockBuy` / `stockSell`). |

`StockCompanyModule.onTrading`'s ownership events and its `retains` set feed only the
source holdings list; the port derives holdings from `owned > 0` (P8-16).

## Decisions applied

> **P8-16 update.** The owner corrected ECON-D018 as **ECON-D038**: trades are now
> admitted only while the market is open (weekdays 09:00–17:00), and the `company`
> quote's reason is `operationUnavailable` outside hours. The owner also kept the
> ECON-F004 reading (refuse above the MAX). The night and weekend cases below describe
> P8-15; see [the stock market panels](web-parity-economy-stock-panels.md).

- **ECON-D018 (retain): no trading-hour gate.** Trades are admitted at any game time.
  `StockMarketSchedule.Status` (営業中/時間外/休日) stays informational. The tests trade
  on a Saturday (holiday) and on a Monday at 21:59 (closed).
- **ECON-D019 (owner-directed correction).** ExAV evaluates the commission, the totals,
  the price impact and the post-sale book cost in Int32 and wraps on large trades. The
  port computes them in checked Int64; each site carries the required comment. The
  stored Int32 price (and the average a sale stores) narrows with a check. A value out
  of range refuses the trade atomically (`StockRefusal.Overflow`). Normal-range values,
  SCN-029 included, are unchanged.
- **ECON-D025 (retain).** Average cost includes the commission and is truncated; after a
  sale the book cost is the prior average times the remaining units; the per-share
  price is the unit price / 100, truncated, and each traded price merges into today's
  candle.

### FIFO revalidation and finding ECON-F004

The source form fills the buy editor's maximum from `calcBuyableStocks` when a company
is selected, and `StockData` clamps a buy to the float and a sale to the holding. The
port keeps those clamps in `Buy`/`Sell`, which reproduce every P8-02 case. The command,
like the bank's, carries what the reviewing client offered; FIFO execution revalidates
it against the current state and refuses rather than re-clamps:

- the quoted unit price must still be current (`staleRevision` otherwise);
- a buy may not take more units than the market floats, and a sale no more than are
  held (`StockRefusal.Quantity`);
- a buy may not exceed the MAX that the current cash allows (`StockRefusal.Funds`).

ECON-D018 records that "FIFO price/quantity/cash revalidation still apply". The only
cash bound in the source is that MAX. **ECON-F004** (flagged for owner review):
`NumberEditEx` clamps its `+` and MAX buttons to `numberMax` but not typed digits, and
`StockData.buy` checks no cash. A player can therefore type a larger purchase in ExAV
and spend into bankruptcy rescues. The port reads ECON-D018's cash revalidation as the
MAX with the current cash, so a typed purchase above it is refused, and a MAX purchase
never needs a rescue (it spends at most 99.99% of cash). If the owner prefers the
source behaviour, the change is one line in `StockTrading.Trade` plus the tests and this
note.

## Authority

- **Quote.** The existing `company` subject: the amount is the unit price and the
  fingerprint is that amount. A stock update reprices every company every three game
  hours, and every trade moves its own company's price, so either makes an issued quote
  stale. A move by another company does not.
- **Command.** `tradeStock` carries the `company` query, `action` (`buy`/`sell`), a
  positive `amount` in units and `expectedPrice` (the quoted unit price). It joins the
  FIFO; Observers are refused before dispatch.

  | Outcome | Code |
  | --- | --- |
  | Wrong subject, unknown action, `amount < 1` | `invalidInput` |
  | Quote consumed or older than the current price, or company no longer listed | `staleRevision` |
  | Too many units (float or holding), above the cash MAX, stored price out of range | `operationUnavailable` |

  A refusal books, changes and draws nothing. An accepted trade republishes the whole
  `stocks` field (about 200–240 KB, the P8-14 bound of 300,000 bytes); a smaller live
  projection still needs a protocol change (P8-16/P11).

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
cd web && deno task check && deno task test
python3 -m unittest discover -s scripts/tests
python3 scripts/economy-fixtures.py --check [--source-root <archive>]
python3 scripts/review-economy.py --check [--source-root <archive>]
```

`StockTradingTests` drives production code:

- all 5 P8-02 `stockTrades` cases, 16 operations, against the adapted literals: amounts
  after the clamps, ownership events, commission, booking, price, counts, book cost,
  average and per-share price, with each traded price ending today's candle. The two
  normal-range cases equal the source result. The Int32-boundary case books
  2,168,470,000, 2,170,061,420 and 4,254,329,099; the stored-price case is refused;
- all 71 `stockCompanies` MAX purchases at 15,000,000,000 (ECON-F002): the buyable
  units, product and adapted spend, each booked exactly by the authoritative trade
  without a rescue (61 products and 62 spends past Int32), and one more unit refused;
- the holdings getters (average, assessed value, benefit per unit) and the MAX;
- **EXAV-SCN-029**: buy 10 units at 10,000, sell 4. Cash 1,000,000 → 938,996, six units
  held, price 10,060, book cost 60,600, today's candle 100/101/100/100, two Others
  entries (spend 101,000, earn 39,996) and no other company changed. It runs once
  through `StockTrading.Trade` and once through `tradeStock` commands on a Saturday,
  with no clock movement between the trades, and the save reopens exactly;
- refusals: above the cash MAX, above the float, selling more than held, zero units,
  an unknown company and a stored price past Int32, each atomic; the MAX itself and
  selling everything are admitted;
- session authority on a bundled world run to Monday 21:59 (closed): Observer refusal,
  invalid shapes, a gone company and a wrong price as `staleRevision`, a sale with
  nothing held and an over-float buy as `operationUnavailable`, a second trader's buy
  made stale by the first's price impact, a fresh quote made stale by the 22:00 update,
  a full sale at the new price, no other company changed, and an exact reopen.

## Handoff to P8-16

- Trade with `tradeStock` under a `company` quote; show fee and total from the same
  arithmetic (`Commission`, `BuyTotal`, `SellTotal` — port them to TypeScript or read
  them from a quote) and fill MAX from `BuyableUnits` with the current cash. Expect
  `staleRevision` after every three-hourly update and after any trade of the same
  company; re-review rather than resubmit.
- Holdings: `owned > 0`, with `AverageCost`, `Assessed` and `BenefitPerUnit` as defined
  above (all derivable from the published company).
- **Plan wording to reconcile:** P8-16's acceptance names a "closed-market rejection".
  Under ECON-D018 nothing is rejected outside hours; the status is a label. P8-16
  should show the status and prove a night or weekend trade succeeds, unless the owner
  decides otherwise.
- Event news needs the owner's approval of a concrete design first (ECON-T008).
- P8-21's balance sheet values securities at `Assessed` (ECON-D007).
