# P8-23 integrated economic scenario — 6 December 2026

P8-23 runs every P8 economy system together in the P7 mixed city across a fiscal
year end. An independent model predicts the outcome. The owner's commands extend the
P7-29 city with:

- a soccer stadium by the west station;
- bank deposits and a loan;
- stock trades;
- the purchase and sale of a subsidiary;
- stadium investment.

The city then runs on the production minute from Sunday Y1-01-01 08:00 to Monday
Y1-04-10 12:00. The model predicts every economy journal entry, every subsidiary
listing, every stock event date, every game and the stadium's population, plus each
named milestone's per-genre report, cash, bank, market, subsidiaries, stadium and
balance sheet. Production equals it everywhere. Each milestone's twin, reopened a day
earlier, is byte-identical. The EN/JA browser journey reads the same values across
the April 1 rollover and at the horizon.

Delivered at bundled browser/portable scope. There is no production, protocol (17),
save (14), content or catalog change.

## The scenario

The world is the P7-29 commands-built city (`MixedCityScenarioTests.Constructed`):
seed 3, a 64×64 world, two stations, two trains and three catalog structures, at
minute 480. That clock is three months before the 08:00 April 1 world start that new
worlds use, so the first fiscal year end comes after 90 days. A year-long run (needed
for 1-year deposit maturity and loan due) takes about 5½ minutes and grows to 137
structures. That is too slow for a domain test and a browser fixture producer, so
those two event classes are left to P8-25 (see Limits).

The test (`IntegratedEconomyScenarioTests`) sends only `SessionHost` commands. Each
is previewed or quoted first. Bank and stock commands run at 10:30 on weekdays, when
both are open.

| When | Command |
| --- | --- |
| Y1-01-01 08:00 | `editFixedCity`: the Soccer stadium at (8,28), 13 cells from the west station and 32 from the east |
| Y1-01-02 10:30 | Deposit 2,000,000,000 for 1 year (id 1) and 500,000,000 for 3 years (id 2); borrow 1,500,000,000 for 1 year (id 3); buy 30 units of 1801 and 10 of 1802 |
| Y1-01-09 10:30 | Reinforce and PR the stadium |
| Y1-01-23 10:30 | Buy subsidiary 134 (the P7 half building, listed since Y1-01-17 12:43) |
| Y1-02-06 10:30 | Repay 500,000,000 of loan 3 |
| Y1-03-06 10:30 | Repay loan 3 in full (its amount today, 1,004,771,644) |
| Y1-03-13 10:30 | Cancel deposit 1 now (2,000,000,000; no whole year has passed) |
| Y1-04-03 10:30 | Sell 15 units of 1801; buy 20 units of 1942 |
| Y1-04-04 10:30 | Sell subsidiary 134; borrow 300,000,000 for 3 years (id 4) |

What happens:

- The stadium completes at Y1-01-03 16:15 and books 330,000,000 under SoccerTeam.
- It plays five games, four of them before April 1. Its special listener reaches only
  the west station, where each returning crowd (audience/3, from +1 h to +3 h) joins
  the city's own passengers.
- 79 city companies complete, most of them from development, and are repriced 123
  times. There are 11 listings and 8 delistings, including the delisting when 134 is
  bought. (Before the 24 December 2026 plugin prices these were 57, 87, 10 and 5.) The fixed house and apartment were built from the catalog, so they complete
  as owned and never list.
- The stock market opens at the first minute. Its economic events start firing after
  the April 1 world start: 10 event dates move by Y1-04-10.

## Milestones

| Name | Minute | Shows |
| --- | --- | --- |
| `opened` | Y1-01-02 10:30 | The bank instruments and holdings just bought |
| `firstGame` | Y1-03-06 22:00 | The first game's crowd has gone home; loan 3 is closed |
| `yearEnd` | Y1-03-31 23:59 | The fiscal year's totals in `thisYear` |
| `april` | Y1-04-01 00:00 | Every genre's year has become `lastYear`; only the 00:00 station charges are in the new year |
| `horizon` | Y1-04-10 12:00 | A new 3-year loan, the third holding, 134 sold and relisted, five games played |

## Independent model

`scripts/economy-integrated-scenario.py --check` re-derives the record,
[economy-integrated-scenario.json](parity/economy-integrated-scenario.json). It
imports no production, client or content-compiler code. It combines the earlier
slices' models:

| System | Model |
| --- | --- |
| Stocks | The P8-14 market model (`economy-stock-traces.py`), opened at minute 480. A clock before the world start seeds its event dates from day 1 (ECON-D037). The owner's trades follow `StockData.buy/sell` under ECON-D019 checked arithmetic and the ECON-D038 hours gate; each trade moves its own company's price and candle. |
| Bank | The P8-11 decided rules (ECON-D011/D012/D035/D036): rates, limit, partial and closing repayment, cancellation and the running totals. As a cross-check, the P8-02 oracle's `bank_trace` in decided mode must book the same entries and totals. |
| Stadium | The P8-18 season model (`economy-stadium-traces.py`) from the completion minute, with reinforce/PR. The first-fixture offset uses the source's C# remainder, because before the 08:00 world start the elapsed time is negative. Python's floored `%` would move every first fixture by a day. |
| Subsidiaries | `SubsidiaryCompany` from completion: the valuation from zero, then repricing to the current valuation (ECON-D010), the Next(10) listing for unowned companies on `subsidiaries` (ECON-D009) and the 14–28 day reschedule on `time-length`. It also covers the owner's purchase and sale (ECON-D008). The model predicts every repricing date itself. |
| Reports | P8-22's six calendar periods, with fiscal years from April 1. Each P4–P7 entry's genre comes from its operation's row in [registered-contributions.json](parity/registered-contributions.json). Each economy entry's genre comes from its ExAV call in the P8-01 `sourceBookings` table. |
| Balance sheet | The P8-21 named quantities: bank running totals (ECON-D041), assessed holdings, owned subsidiaries at market price, parcels at their sale value and trains at `Train.sell`'s reimbursement (ECON-D042). |

The record's production inputs are limited to the following. The C# test asserts
each one against the run.

- The stadium's completion minute (its construction stages).
- Each city company's completion: minute, id, kind, structure price, land value, and
  whether it completes owned (the source constructor's caller rule). Also each
  company's place among the repricings due in the same minute, read from the clock's
  registration order. It mattered once in the 6 December run: company 538 completed at Y1-04-07 12:18,
  after one repricing in that minute, and both draw on `time-length`.
- The land value at each repricing, keyed by minute and company. The model must
  schedule exactly those repricings. A land value at any other minute is refused.
- Company removals (none occurred).
- The owned parcels' land values at each milestone (the balance sheet's land line).
- The P4–P7 bookings summed by day and operation. A milestone's day is split at the
  milestone minute. Fares, operating costs, construction and development come from
  the journal as data; their genres come from the P8-22 map. An economy operation is
  refused here.

## Domain (`IntegratedEconomyScenarioTests`, 3)

- **Prediction.** The record's scenario (seed, clock, actions, fleet, stadium lot) is
  the test's. Its production inputs equal this run's. Then every economy journal
  entry in journal order (26), every listing change (19), stock event date (10), game
  (5) and population change (16) equals the record, and so does each milestone's
  observed state:
  - the sales report's six periods for all five genres, and cash;
  - the bank's loans, deposits, totals and limit;
  - all 71 companies' prices, holdings and book cost, the event dates and the economy
    trend;
  - every subsidiary's price, land value, listing and ownership;
  - the stadium's levels, record, population, fixtures and past games;
  - the balance sheet.

  For every genre, the year-end `thisYear` equals April's `lastYear`.
- **Stadium service.** The stadium's special listener reaches only the west station.
  Each game's crowd is its population from +1 h to +3 h.
- **Twins.** Each milestone save reopens exactly. A run from the save one day earlier
  replays the same commands and produces the same bytes.

The run takes about 70 seconds (Release).

## Browser (`integrated-economy.spec.ts`)

The generated `integratedEconomy` family holds the production saves at `yearEnd`,
`april` and `horizon`. An EN desktop Owner and a JA narrow touch Observer read the
record:

1. At Y1-03-31 23:59, the sales report's this-year totals: all five genres for the
   Owner (display editor) and the default three for the Observer. Both read cash, and
   the Observer reads the balance sheet.
2. A shell Step reaches April 1 00:00. On both peers each genre's last year is the old
   this-year and the new year holds only the 00:00 charges. The balance sheet moves.
   The downloaded live world equals the production `april` save.
3. At the horizon: the balance sheet (Owner), the bankbook's loans, deposits and
   totals, the stock holdings' book cost and assessed value, and the stadium's
   strength, popularity, season record and recent results (score and attendance),
   picked on the map with Inspect.

## Limits

- **Horizon.** The horizon is about 100 days. Deposit maturity, loan due and the
  30-day loan warning need terms of at least a year. They are proven against the
  P8-02/P8-11 bank traces on the detached clock, not in this city. P8-25, which must
  replay "deposit maturity, loan due … against the 23 oracle", has to extend this
  scenario or run the year on a lighter world. The model refuses a bank timer inside
  its horizon rather than predict one it has not been checked against.
- **Fares and operating costs.** These are P4–P7 data, classified by genre. They are
  not predicted passenger by passenger: the city's own producers and its development
  share the stations with the stadium. P8-20's model covers a stadium that is a
  station's only supply.
- One seed and one command schedule.
