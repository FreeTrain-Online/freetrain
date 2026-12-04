# P8-09 subsidiary market domain

P8-09 ports the ExAV subsidiary market as game rules and an authoritative command:
listing and delisting on repricing, the market list values, buy and sell, and the
ECON-D010 price correction. The browser panel is P8-10. The authority is stable ExAV
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, `core/world/subsidiaries/`
(`SubsidiaryCompany`, `SubsidiaryMarket`, `Parameters`, `MarketWindow`) and the owners
that create companies (`Commercial`, `VarHeightBuilding`, `HVStructure`).

The wire stays **protocol 16** and saves stay **Save 13**. The `tradeSubsidiary`
command and three quote columns are added to protocol 16 (as P8-06/07 added their
queries to protocol 15). Snapshot, delta and save shapes do not change.

## Rules

| Source | Port |
| --- | --- |
| `SubsidiaryCompany(owner, initiallyOwned)`: first price update from zero; owned companies join SELL; one-shot repricing in 14–28 days | P7 completion, unchanged. Catalog construction starts owned and development starts unowned (P7 `Owned`). A half owner starts subsidiary-unowned. |
| `clockHandler`: update the price; if unowned, a listed company leaves BUY, otherwise `random.Next(10) == 0` lists it; reschedule | P7 `citySubsidiaryReprice` plus `SubsidiaryMarketSchedule.Reprice` between the price update and the `time-length` reschedule, on the saved `subsidiaries` stream (ECON-D009). Owned companies draw nothing. |
| `updateCurrentPrice`: `price += structurePrice + totalLandValue; price += 10 × profit` | **ECON-D010** (owner-directed correction): the current valuation is assigned. See below. |
| `profit`, `cost`, `sales` (`Parameters`) | `CityValuation.Profit`, `OperationCost` (`profit(T, 0) + L`), `Sales` (`cost + profit`), from the owner's current structure price and the land value of the last repricing, as the source getters read them. Profit and sales can be negative. |
| `buy()`: asserts unowned and on sale; BUY.remove, SELL.add, spend the current price under 子会社 | `SubsidiaryTrading.Trade(…, Buy, …)`: delists, takes ownership and spends `MarketPrice` (Subsidiaries genre, operation `subsidiaryBuy`) in one detached successor, with its own bankruptcy rescues. |
| `sell()`: asserts owned; SELL.remove; earn the current price | `Trade(…, Sell, …)`: drops ownership and earns `MarketPrice` (`subsidiarySell`). It does not list the company; a later repricing may. |
| `onOwnerRemoved`: leave BUY or SELL; unregister the clock | P8-04 teardown, unchanged: demolition, reclamation and replacement drop the listing, the owned half and the callback in the removing successor. |

**Ownership (ECON-D008).** Fixed (`Commercial`) and variable owners keep subsidiary
ownership in P7 `CityStructure.Owned`, which is also the development protection and
the spatial owner flag, so buying protects a company and selling exposes it to
development. `HVStructure.isOwned` is always true: half owners keep protection, and
their subsidiary ownership is the separate `OwnedHalves` list.

**Market lists.** `SubsidiaryTrading.Market` returns the SELL list (every owned
company) and the BUY list (every listed company). The source window inserts each
addition at the top, so the BUY list is newest listing first, with structure id
breaking ties (ECON-D009). Profit, cost and sales come with each row.

**Debug assertions.** Release ExAV skips `Debug.Assert(!isOwned)`/`Debug.Assert(onSale)`,
but `MarketWindow` only offers the companies in its current list, so a failed
precondition has no reachable source path. The port rejects it.

## ECON-D010: assigned price

ExAV adds the whole valuation to the list price at every repricing. The list price
therefore grows without bound, about 17 times per game year, and every purchase, sale,
ULV entity value and balance line inherits the runaway. Under ECON-POLICY-001 the port
assigns the valuation instead (`CityValuation.Reprice`, code comment at the site).
This supersedes CITY-D015's accumulation clause. Completion from zero gives the same
first price in both. P7-02's three `valuation` literals keep the source cumulative
price: `CityStateTests` checks that they are the running sum of the port's
per-period prices. P8-02's market traces carry both prices for every event.

## When a world has the market

P8-04 ran market selection only in worlds that carried economy state, and no P7 or
new world did. ExAV creates `SubsidiaryMarket.BUY`/`SELL` in `World.otherObjects`
on first use, so every world with companies has the market. P8-09 therefore treats
a city world **without economy state as the empty economy**:

- repricing draws and lists as above, and the world gains its economy state with its
  first listing;
- a trade on such a world materializes the state in the same successor;
- `POST /api/economy/preview` inspects a `subsidiary` subject in any city world (other
  subjects still need their state), and the browser's `economyQuery` follows the same
  rule.

An absent economy and an empty one behave identically. A Save 13 city without an
economy section reopens and continues exactly, with no migration, no format change
and no new invariant. The live projection attaches the section with the existing
`replace` patch when it first appears.

## Command and quote

`tradeSubsidiary` carries an `EconomyQuery` (subject `subsidiary`, structure id),
`action` `buy` or `sell`, and `expectedPrice`. It joins the command FIFO (ECON-D031):

| Condition at execution | Result |
| --- | --- |
| Observer | `notAuthorized` |
| Owner or Operator, quote current, trade allowed | accepted; one Subsidiaries receipt at the price |
| Price differs from `expectedPrice`, or the reviewed company was repriced, listed, delisted, bought, sold or removed | `staleRevision` |
| Fresh quote, but buying an unlisted or owned company, or selling an unowned one | `operationUnavailable` |
| Other subject or action | `invalidInput` |

A subsidiary changes only when it is repriced or traded, so its whole inspection
(listing, ownership, price and columns) stays in the quote fingerprint. Stadium, bank
and stock subjects still commit only to amount and outcome. A clock tick alone keeps
the quote. Preview, rejection and cancellation book nothing, mutate nothing and draw
nothing. Receipts deduplicate as for every command.

`SubsidiaryQuote` gains `profit`, `sales` and `cost` (signed `Money`). The socket
shape check admits `tradeSubsidiary` so the session names every refusal.

## P7 trace rebase

The listing draw and ECON-D010 change P7 behavior in exactly the two places P8-01
recorded. Draws use the separate `subsidiaries` stream, so no other stream changes.
In the P7-29/P7-31 seed-3 city:

- nothing changes before minute 14,640 (the P7-29 milestones and its independent model);
- the first repricing is at minute **23,803**. Up to 1 February there are three
  repricings. The owned catalog house and apartment draw nothing. The half building
  (id 134, entity-owned but subsidiary-unowned) draws `subsidiaries` once, gets 0 and is
  listed, so the world gains its economy section then;
- prices after each repricing are the assigned valuation, which also lowers the ULV
  entity value of fixed owners.

`MixedCityContinuationTests` now classifies `subsidiary-reprice`, `subsidiary-draw` and
`subsidiary-listing` and cuts at their first occurrence (minute 23,803): 30 classes,
67 branches. Every reopened branch continues exactly. The P7-29 development witnesses
(`MixedCityScenarioTests`) and land-trade witnesses pass unchanged.

## Recorded notes

- **Sale after removal (P8-02 `market-remove-owned`).** The oracle sells the removed
  company, because `onOwnerRemoved` leaves `_isOwned` set and the object alive. The
  window has already dropped it from SELL, so no reachable source path exists. The
  port has no company to sell and rejects the action. The test checks every other
  event and receipt of the trace, and excludes that source-only receipt.
- **Equal price after repricing.** With ECON-D010 an unchanged land value gives an
  unchanged price. A repricing still revises the company, but an owned company's quote
  stays valid when nothing it shows changed.
- **No new owner decision.** The materialization rule follows source
  `theInstance(...)`; it is recorded here, not in the decision register.

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
deno task --cwd web check
deno test -A --no-check web/tests/contracts.test.mjs web/tests/economy-state.test.ts
python3 scripts/review-economy.py --check [--source-root <archive>]
python3 scripts/economy-fixtures.py --check [--source-root <archive>]
python3 -m unittest discover -s scripts/tests
```

| Test | Covers |
| --- | --- |
| `SubsidiaryMarketTests` (10) | All 14 `subsidiaryParameters` cases. All 6 `subsidiaryMarket` traces through the production repricing callback on a world without economy state, `SubsidiaryTrading.Trade` and P7 removal: every draw in order, due time, listed/owned/city-owned flag, adapted price, entity value, profit/cost/sales and list membership. Receipts match the adapted amounts; the source cumulative price matches the source literal. A drained-cash buy with rescues. Session: roles, stale price/listing/consumed quote, unavailable trades, invalid shapes, Operator sale materializing the economy, FIFO double buy, half-owner buy/sell keeping protection, and save round trip. |
| `EconomySchedulerTests` | An economy-less city world draws exactly as one with economy state. |
| `CityStateTests` | ECON-D010 assignment against the P7-02 cumulative literals. |
| `AccountReportTests` | Socket shape check for `tradeSubsidiary`. |
| `MixedCityContinuationTests` | The rebased seed-3 trace with the three subsidiary boundary classes. |
| `contracts.test.mjs`, `economy-state.test.ts` | Command fixture `command-subsidiary.json`; the quote's new columns; subsidiary inspection without economy state. |

P8-10 delivers the market panel, Go to, the city inspector's ownership and market value
and the EN/JA browser journeys: see [subsidiary trading](web-parity-economy-market.md).
