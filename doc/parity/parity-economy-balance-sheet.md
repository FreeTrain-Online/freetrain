# Computed balance sheet (P8-21)

**Delivered 6 December 2026 at bundled browser/portable scope.**

ExAV's Game menu has a **Balance Sheet** (バランスシート) item. It opens
`BalanceSheetForm`, which shows `core/res/balanceSheet.html` in a web browser control.
That page holds literal sample values: 資産評価 (Asset Value) 123, 資金 (Funds)
500,000,000 and 負債 (Liabilities) 111. It also asks for a redesign. Nothing is bound
to the game, so the source has no balance-sheet behavior to port.

The port replaces the page with a **computed, read-only sheet**. The sample
values and the redesign request are not shown (ECON-T004).

## Owner-approved definition

ECON-D007 (P8-01) fixed the lines. On 6 December the owner asked for a comparison with
ExAV's own valuation logic before approving it. The comparison found two differences,
and the owner decided both:

| Decision | ECON-D007 said | ExAV logic | Decided |
| --- | --- | --- | --- |
| ECON-D041 (amends D007) | Deposits and loans at each instrument's `amountToday` | `BankModule.totalDeposit`/`totalDebt`: running totals that are rebuilt from `amountDue` at each recalculation and moved by principal and repayments in between. The sales report's Borrowings (ECON-D005) and the bank counter already show them. | Use ExAV's totals, so the sheet agrees with the sales report and the bank counter. A running total can differ from any sum of the instruments, and can even be negative (ECON-D011/D035). It is shown as it is. |
| ECON-D042 (amends D007) | Trains excluded: "no source valuation" | `Train.sell` reimburses `type.price(length) / (useYears + 2)` under Rail service. The port already uses this as `RollingStock.ResaleValue` (P5 `FleetTrading`). | Add a Trains line at that resale value. A train without a purchase time is worth 0, because the source books nothing for it. |

Every line names its ExAV quantity:

| Line | ExAV quantity | Port source |
| --- | --- | --- |
| Funds (資金) | `AccountManager.liquidAssets` | `ConstructionAccounts.Cash` |
| Bank deposits (預金) | `BankModule.totalDeposit` (ECON-D041; ECON-D011 sums deposits) | `BankState.TotalDeposit` |
| Stocks (保有株式, assessed) | `StockCompanyModule.calcTotalAssessedAmount`: `StockData.assessedAmount` = `currentPriceU × numOwn` over the retained stocks. ExAV defines it but never calls it. | `StockTrading.Assessed` over companies with `Owned > 0` |
| Investment properties (子会社, market price) | `SubsidiaryCompany.price` of the owned companies (the 自社 list's 評価額) | `SubsidiaryTrading.Market(Sell)`, halves by `OwnedHalves` (ECON-D008), price by ECON-D010 |
| Land (土地, sale value) | `World.landValue` at each owned `LandPropertyVoxel`, which is what `LandPropertyController` earns when it sells the parcel | `CityHeat.Value` at each `CityProperty` |
| Trains (車両, resale value) | `Train.sell` reimbursement (ECON-D042) | `RollingStock.ResaleValue` |
| Bank loans (借入金) | `BankModule.totalDebt` (ECON-D041). The core `Debt` list is always empty (ECON-D005). | `BankState.TotalDebt` |

Asset value is Funds plus the five asset lines. Liabilities are the loans. Net
position is asset value minus liabilities, and it may be negative. Track, stations,
the stadium and other structures have no sale value in ExAV, so they are not counted.
Any further line needs a new decision.

Code comments record the decisions. `BalanceSheet.cs` holds ECON-D041 and ECON-D042,
and `DecimalInt128Converter` holds the Int128 rule.

## Server

- `BalanceSheet.Compute` ([BalanceSheet.cs](../../src/FreeTrain.Online.Simulation/BalanceSheet.cs))
  values every line from the construction state at a game minute. The minute matters
  because train resale ages in whole years.
- Every line and total is an `Int128`. Each line sums Int64 money, so a sum can pass
  Int64 even when no single booking can. Reports must never throw (ECON-D033). The
  wire carries the values as canonical decimal strings (`WideMoney`).
- `POST /api/economy/balance-sheet` is additive within protocol 17. It takes the sales
  report's `AccountReportQuery` and is fenced the same way: exact, unless `latest`
  admits a newer observation, and never ahead of the session. It returns a
  `BalanceSheet`: `cash`, the five asset lines and `loans` (each an amount and a
  count), `assets`, `liabilities`, `net`, the journal cursor and the observed revision
  and minute.
- The endpoint is read-only for every role. Reading it books nothing, mutates nothing,
  draws nothing and stores nothing.
- No snapshot, delta, command, save, content or limit changes. Save 14 and protocol 17
  are unchanged.

## Browser

- **Opening the panel.** **Balance sheet** (バランスシート) follows the sales report in
  the Game menu ([BalanceSheet.svelte](../../web/src/BalanceSheet.svelte), registered as
  `balance`). Every role can open it, Observers included, and it never pauses shared
  time. Worlds without a mixed economy say that the report is unavailable.
- **Layout.** The panel keeps the sample page's two boxes:
  - **Asset value** (資産評価) with its total, then Funds and the five asset lines;
  - **Liabilities** (負債) with its total and Bank loans.
- **Rows.** Each line shows how many items it values: instruments, companies,
  parcels or trains.
- **Net position.** Net position (純資産) follows the boxes, with the observed game
  time. Negative amounts are marked. The boxes wrap on a narrow screen.
- **Help.** The panel has no help text. The owner removed it on 27 December 2026; the
  player's manual explains the valuation under City and economy → Read the accounts.
- **Refresh.** The panel reads the server once per change of what the sheet reads.
  That covers:
  - the journal cursor, which catches every trade and fare;
  - the bank totals;
  - the price of each held company;
  - each owned company's repricing;
  - the land parcels, city settings and heat timer;
  - each train's whole years since purchase;
  - the game hour, because stations add heat within the hour.

  A minute alone never refetches. One request is in flight at a time.
- **Checks.** The client rejects a sheet that does not add up exactly (BigInt), as
  well as a stale or malformed one.

## Scenario and independent prediction

`BalanceSheetTests` builds a mixed economy through production commands only. It
starts from a city world on its Saturday 08:00 start with:

- company 1 (fixed, owned), company 2 (fixed, listed) and company 3 (half, listed);
- one fixed, uneven heat field, so parcel values differ.

On Monday Y1-04-03 at 10:00, with the market and bank open, it:

- buys company 3, the half, so ownership is recorded in `ownedHalves`;
- buys a 2×2 land parcel;
- buys 30 units of 1801 and 10 of 1802;
- buys two 3-car trains;
- deposits 1,000,000,000 for 3 years and borrows 500,000,000 for 1 year.

The **open** save is Monday 12:59, paused (`web/tests/fixtures/balance-sheet-v14.json`).
The **stepped** save is one Step later (`.stepped.json`), after the 13:00 stock
update has repriced the holdings.

The [retired balance-sheet checker](README.md#retired-audit-tools)
predicted both sheets from each save's JSON and the catalog's train prices.
It imported no production code. For each line it:

- replays cash from the journal and checks every `cashAfter`;
- reads the bank totals;
- sums price × units over the holdings;
- picks owned companies by flag, or by `ownedHalves` for halves;
- maps each parcel to its storage cell, reads `Q[h+1, v+1]` (CITY-D001) and computes
  `int(Q^power) × 10`;
- computes `price × cars / (years + 2)` for each train.

The checked record is [economy-balance-sheet.json](economy-balance-sheet.json).
A tmp builder authored it once, and the script only compares against it.

| Line | Open (12:59) | Stepped (13:00) |
| --- | --- | --- |
| Funds | ¥14,258,756,105 | unchanged |
| Bank deposits (1) | ¥1,000,000,000 | unchanged |
| Stocks (2 companies) | ¥722,630 | ¥724,380 |
| Investment properties (2) | ¥225,379,900 | unchanged |
| Land (4 parcels) | ¥1,610 | unchanged |
| Trains (2) | ¥90,000,000 | unchanged |
| **Asset value** | **¥15,574,860,245** | **¥15,574,861,995** |
| Bank loans (1) | ¥500,000,000 | unchanged |
| **Net position** | **¥15,074,860,245** | **¥15,074,861,995** |

The land is cheap because land value is `int(Q^0.3) × 10` yen per cell at this heat.
That is ExAV's scale, not a port choice.

## Verification

| Evidence | What it checks |
| --- | --- |
| `BalanceSheetTests` (4) | Both committed saves are the deterministic build. Their hashes and production sheets equal the independent record. A live Step turns the open save into the stepped save byte for byte and changes only the stocks line. Each line equals its named quantity: the bank totals (and the sales report's Debts), `Assessed`, the 自社 list, a whole-parcel sale preview and both trains' sale quotes. Resale is price/3 a year later. The report is read-only for every role and keeps the sales report's fence. A world without economy, city or fleet reports funds only. Int128 totals beyond Int64 stay exact, and the converter accepts only canonical decimal strings. |
| `ContractTests` | `prototype/protocol/fixtures/balance-sheet.json` (the open report) round-trips. |
| `scripts/tests/test_economy_balance_sheet.py` (8) | The record check; storage mapping and the CITY-D001 cell; resale by whole years and with no purchase time; running bank totals, including a negative one; exclusion of unowned and unheld items; journal replay. A tampered amount, save hash, decision list, scope or digest fails. |
| `web/tests/balance-sheet.test.ts` (4) | The contract fixture is the predicted open sheet, row by row. Sheets that do not add up, or are stale or malformed, are refused, and Int128 totals parse exactly. The refresh key moves with every input but not with a minute inside the hour. EN/JA text exists for every row. |
| Chromium `balance-sheet.spec.ts` | An EN desktop Owner and a JA narrow touch Observer read the predicted open sheet. Both see the labels, counts, totals and net position, and the panel has no command. A shell Step makes both peers show the stepped sheet. The sales report's Borrowings and Funds equal the sheet's loans and funds. Escape closes the panel, and reopening reads the sheet again. |

There is no native or optional evidence. The slice gives no P8-exit credit.
