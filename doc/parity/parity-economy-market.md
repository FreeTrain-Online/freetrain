# P8-10 subsidiary market browser workflow

P8-10 ships ExAV's market window (`MarketWindow`, title 子会社取引, menu 子会社売買)
as the browser's **View ▸ Property market** panel. It builds on the
[P8-09 subsidiary market domain](parity-economy-subsidiaries.md): listing on
repricing, ownership, profit/cost/sales and the authoritative `tradeSubsidiary`
command. The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`core/world/subsidiaries/MarketWindow.cs`.

The wire stays **protocol 16** and saves stay **Save 13**. One read-only query is
added within protocol 16 (as P8-06/07 added theirs to protocol 15). Snapshot, delta,
command and save shapes do not change.

## Source window and port

| Source (`MarketWindow`) | Browser |
| --- | --- |
| Toolbar toggles 自社 (`tbModeSell`, pushed when the window opens) and 他社 (`tbModeBuy`); switching resets the list | The panel opens on My properties (自社). For sale (他社) lists properties available to buy. Arrow keys, Home and End switch it. Switching clears the selection and any open review. |
| `ListView` columns 名前, 評価額, 収支, 売上, 経費 (`owner.name`, `currentMarketPrice`, `profit`, `sales`, `cost`) | A table with the same five columns. Each name cell also shows the owner's location. The English headings are Property, Market value, Net income, Revenue and Expenses. The footer explains that the operating figures are annual estimates. Money uses the raw-amount mapping (ECON-D032); negative values are marked. |
| `onAdded` inserts at the top; `onRemoved` drops the row; `onPriceChangedV` updates it | Lists come from the server (below) and refresh live when any company is listed, delisted, bought, sold, repriced, completed or removed. BUY is newest listing first, with structure id breaking ties (ECON-D009). SELL is every owned company in city structure order (the source's hash order is not reproducible). A company leaving the shown list drops the selection. |
| 移動 (`tbGo`): `primaryMapView.moveTo(owner.locationClue)`, enabled with a selection | **Go to** frames the owner on this browser's map. It is local: no command, no world change. |
| 購入/売却 (`tbOK`): `selectedProperty.buy()` / `sell()` immediately | **Buy**/**Sell** first reviews the company's current quote (`/api/economy/preview`), then shows the name, location, profit, sales, expenses and price with **Confirm purchase/sale** and **Cancel** (ECON-D031). Only Confirm sends `tradeSubsidiary` with the reviewed price. |
| — | **Details** opens the company in the city inspector (a browser addition; the source has no equivalent). |
| `SubsidiaryMarket.BUY`/`SELL` events, no roles | Owner and Operator trade; Observers see the lists, Go to and Details, but Buy/Sell stays disabled with a note, and the server refuses their command (`notAuthorized`). |

Selection, mode and review are local to each browser. Panels never pause shared time.

## List query

`POST /api/economy/subsidiary-market` takes the sales report's `AccountReportQuery`
(expected epoch/revision/minute, optional `latest`) under the same fence. It returns a
`SubsidiaryMarketReport`: `sell` and `buy` rows, each the P8-09 `SubsidiaryQuote`
(listing, ownership, price, profit, sales, cost), with the observed revision and minute.
It is read-only for every role: no booking, mutation, draw or quote lease. Profit, cost
and sales are binary64 `Math.Log` values (`CityValuation`), so the client reads them
rather than recomputing them. A mixed world without a city has empty lists; other
worlds are `operationUnavailable`. HTTP authorization, compatibility, size limits and
error mapping match `/api/economy/accounts`.

The client validates each report: SELL rows owned and unlisted, BUY rows listed and
unowned with a listing minute no later than the observation, newest first, each company
once, and `sales = cost + profit`. A trade still reviews its one company through the
existing quote, so a list observation never authorizes a trade.

## Live refresh and stale reviews

The panel refreshes when its key changes: epoch, the BUY listing, owned halves, and each
completed company's ownership, price and land value. A clock tick alone does not change
the key. One request runs at a time, with at most one coalesced follow-up, as for the
sales report. A report is shown as current only when its rows, order, ownership, listing
and prices equal the live state.

Like a train sale, a property review can stay open while the clock runs. Confirm
requests a fresh server quote, so the 12-hour quote lifetime starts again for the
transaction. The client checks the property, ownership, listing time, price and
operating figures against the displayed offer before submitting it. The server
revalidates the full quote at execution.

A change of ownership, listing, price or removal invalidates an open review.
The review also closes if the connection drops or the role becomes read-only.
Cancel, Escape and a stale review book nothing and draw nothing. A rejected
confirmation shows the server's reason.

## City inspector

For completed investment properties, **Owner** shows who holds the building.
**Market status** (子会社) shows the available trade at the displayed **Market value** (評価額).

| Owner | Market status | Inspector action |
| --- | --- | --- |
| Your company | Available to sell (自社) | Sell property |
| None | For sale (売出中) | Buy property |
| None | Not listed (他社) | Buy property, disabled until listed |

Both rows use `owned` for fixed and variable buildings and `ownedHalves` for half-voxel
buildings (ECON-D008). A half-voxel building has development protection even before
the company buys it.

The inspector and the Property market share the same price review and confirmation
in `PropertyTrade.svelte`. Escape cancels the review and keeps the panel open.
Trading leaves the building selected in the inspector. The owner, market status and
trade button update on every peer. Observers can inspect a property with the trade
button disabled. Construction sites have no trade button.

## Not shipped

The toolbar's bitmap icons and `ToolBarCustomizerUI` are native presentation. The panel
uses text buttons.

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
deno task --cwd web check
deno task --cwd web test
cd web && deno task build && deno task test:browser:run subsidiary-market.spec.ts
```

| Test | Covers |
| --- | --- |
| `SubsidiaryMarketWindowTests` (3) | The report is exactly `SubsidiaryTrading.Market` for both lists. Each row equals the per-company quote. It is read-only (save bytes unchanged). The exact/`latest` fence and stale epoch/revision/minute. A Step lists company 3 newest first; a buy moves company 4 between lists. A city world without economy state reports its owned companies and an empty BUY list; a mixed world without a city is empty. The committed browser fixture, its two list observations and the shared contract fixture are exactly the deterministic world (`FREETRAIN_SUBSIDIARY_MARKET_OUTPUT` rewrites them). |
| `ContractTests` | `subsidiary-market.json` round-trips. |
| `subsidiary-market.test.ts` (7) | Report parsing and every inconsistency refusal; the source 自社 default; company status for fixed and half owners and without economy state; the refresh key moves with listings, trades and repricing but not with the clock; report currentness; review invalidation, comparison of fresh offers and the trade each list offers. |
| `contracts.test.mjs` | `subsidiary-market.json` validates against the schema. |
| `subsidiary-market.spec.ts` (Chromium) | EN desktop Owner, JA narrow touch Operator and EN Observer on the fixture world: exact rows in both modes for every role, JA headings, keyboard mode switching, Go to moving only the local camera, Observer refusals in the UI and on the server, an Owner review made stale by the Operator's JA purchase (and the held quote refused `staleRevision`), live lists on all peers, the Owner's EN sale with Escape and Cancel booking nothing and one Subsidiaries receipt on Confirm, inspector ownership and valuation (including the half owner), a shell Step listing company 3 on every peer, and a checkpoint restart that reopens the world and lists exactly. The inspector tests also cover a purchase and resale, observer restrictions and a sale confirmed at the displayed price after more than 12 game hours. |
