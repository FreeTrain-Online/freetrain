# P8-02 independent economy, finance and stadium fixtures — 3 December 2026

The [literal fixture set](economy-fixtures.json) supplies **364 cases in
26 families**, bound to the **79 pinned files** of the
[P8-01 economy contract](parity-economy-contract.md) from stable ExAV
2.1.1.12/V2, Git `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, `trunk/`. The
fixtures consume the P8-01 decisions as written. They complete independent
fixture/specification scope only. Economy state, callbacks, persistence,
panels and browser acceptance stay with P8-03 onward. Save11/protocol13, content
identity, limits and shipped EN/JA text are unchanged.

Expectations are source-derived literals, written separately from production.
A one-time worksheet transliterated the C# objects and authored the literals. The
[read-only oracle](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/economy-fixtures.py) then re-derives every case
in a different style: closed-form calendar membership instead of simulated
midnight rollovers, a heap scheduler instead of sorted queues, and a separate
events-XML interpreter. The two derivations agree on all 364 cases. The oracle
imports no simulation, client, content compiler or other fixture evaluator. It
executes no legacy assemblies, writes no files and generates no expectations.

Ordinary checking uses the pinned P8-01 review and the bundled stock data bytes,
hash-checked against the review. `--source-root` also checks original Git source
bytes, the review's exact excerpts and **170 derivation anchors**: the exact
original lines behind each rule and constant. Examples are
`return 5000000-totalDebt;`, `return 0.045+(double)n/200;`, the three attendance
expressions and all 18 opponent rows, which the oracle parses instead of
hard-coding. 112 anchors coincide with P8-01 excerpts and must match them
offline. These checks establish source calculations and artifact integrity. They
do not record original-runtime observations.

| Family | Cases | Boundary / later consumer |
| --- | ---: | --- |
| Genres | 5 | Five genres in registration order with source GUIDs/names; default Rail/Road/Subsidiaries; tab-to-period mapping; 31/12 visible and hidden 32nd/13th slots; null stored list versus unknown-ID null element (source) and default fallback (ECON-D004). P8-03/06/07. |
| Ledger | 7 | Exact-zero cash (no rescue), one/many rescues, 1e10/1e11/1e12 increments, zero-amount bookings, multi-call commands; top-ups excluded from sales; source modal count versus one port notification per rescuing booking (ECON-D006). P8-03/05/08. |
| Bankruptcy settings | 6 | Defaults 1e10 and message on; designer pre-checked first radio, so any other stored value is saved back as 1e10; port admits only the three offers. P8-05/08. |
| Recorders | 6 | Midnight, month-end, April 1 fiscal reset, 40-day and 15-month windows, lazily created zero recorder. EXAV-SCN-025's recorder half reproduced at a real April 1 midnight. P8-03/06/07. |
| Reports | 3 | Six periods per displayed genre, Sales/Expenditures/Balance history columns, negative balances, team genre. P8-06/07. |
| Subsidiary parameters | 14 | Profit/cost/sales across `T<L`/`T=L`/`T>L`, log(1), 1e12 land and negative-profit truncation. P8-09/10. |
| Subsidiary market | 6 | Repricing over several 14–28-day periods; listing/delisting/owned branches; buy/sell receipts; rejected trades; removal while listed or owned; half owner keeps protection; source cumulative price beside the ECON-D010 assignment. P8-09/10. |
| Bank terms | 25 | Principals 100,000 … 5,000,000,000 × 364/365/730/1,095/1,825 days: rates, interestDue, amountDue, label percentages. P8-11/12. |
| Bank hours | 20 | 08:59/09:00/16:59/17:00/17:59/18:00, Thursday/Friday after close, weekend, Monday opening, weekday national holiday open; source `spanToOpen` admission versus the ECON-D014 gate and next opening. P8-11/12. |
| Bank settings | 5 | Bundled manifest (9/17, all four operations), defaults, `available="false"` precedence, 0..24 clamps, equal hours skipping the close timer. P8-11/12. |
| Bank traces | 11 | Borrow, partial/full/multi-loan repayment, MAX fill and clamps, warning, due, deposit renewal compounding, cancel-at-due, early cancellation in years 0/1/2, quick 95/25% deposits; source and corrected traces side by side. P8-11/12. |
| Stock trades | 5 | SCN-029, clamps and rejections, average-cost reset, Int32 boundary at product+commission, stored-price overflow rejection. P8-13/16; consumed through production by [P8-15](parity-economy-stock-trading.md). |
| Stock trends | 14 | Creation draws, rising/falling/still/negative-truncation progressions, apply with/without intensity, setGap without re-aiming and its clamp. P8-13/14. |
| Bundled companies | 71 | Every bundled company: score, sales, benefit, dividend, trend-neutral unit price and the MAX purchase at 15,000,000,000 (ECON-F002). P8-13/15; MAX purchases booked through production by P8-15. |
| Stock accounting | 6 | Undersupplied/saturated branches, negative benefit, trend-applied price with economy dependency, zero total score in both branches (ECON-D024). P8-13/15. |
| Stock schedule | 2 | Updates at 01/04/07/…/22 from an 08:00 creation, new-day/events at 01:00, month-start accounts, UI refresh gate and market status. P8-13/14. |
| Stock events | 6 | `eventSpans` parsing (bundled, the commented suffix list, short and long lists), creation seeding from day-of-month and the firing/rescheduling draw order. P8-13/14. |
| Stock effects | 7 | Ratio/absolute effects on trend, sales, brand and market scale, including the clamp and integer truncation. P8-14. |
| Stock tables | 7 | Weighted branch walks at every boundary; company/business for-each selections. P8-14. |
| Stock event flows | 9 | All nine bundled events: cross-stream draws and target/field applications. P8-14. |
| Stock creation | 2 | Bundled 39-type creation sequence (254 samples) and a synthetic amplitude-0 case. P8-13. |
| Stock log | 2 | First-day zero-low candle, daily roll, month-start candle, per-share truncation, `priceChange`. P8-13/16. |
| Stadium schedule | 92 | Every start month × weekday at 10:00, plus 07:59/08:00/08:10 Friday, Saturday 07:00, midnight and late-December builds: fixture times, night games, opponents, decay and new-year dates. P8-17/18. |
| Stadium games | 23 | All three attendance branches and the cap, score boundaries, win thresholds including negative truncation, December 91-day gap, small capacity, receipts and population phases. P8-18/19. |
| Stadium upkeep | 8 | Decay floor, reinforce/PR caps with unconditional spend, new-year reset and label, removal callbacks (source leftovers versus ECON-D029). P8-18/19/20. |
| Stadium season | 2 | Integrated October-to-April and December-built traces through decay, the new-year reset and the December gap. P8-18/19/20. |

Case classes: **263 source results**, **88 source-and-correction pairs** and **13
plan adaptations**. Corrected outputs always sit beside the source output and
never replace it.

## Owner-directed corrections (ECON-F001)

Each of the eight ECON-POLICY-001 corrections has fixtures carrying both outputs
over identical inputs and draws:

| Decision | Source output | Adapted output | Fixtures |
| --- | --- | --- | --- |
| ECON-D005 | Summary/counter liabilities 0 | Bank `totalDebt` | `bank-loan-full-cycle`, `bank-loan-partial-then-full`, `bank-two-loans-remainder` |
| ECON-D010 | Price accumulates each repricing (7× after six) | Current valuation; receipts book it | four `market-*` traces |
| ECON-D011 | `totalDeposit` follows the debt list; closed loan kept | Deposits summed; removed first | five bank traces |
| ECON-D012 | 5,000,000 − debt | 5,000,000,000 − debt | `bank-loan-limit-clamp`, `bank-two-loans-remainder` |
| ECON-D014 | Counter opens 17:00–17:59 | Refused; next opening shown | five `hours-*` cases |
| ECON-D016 | `warned` false | `warned` true while outstanding | two loan traces |
| ECON-D019 | Int32 wrap (a spend becomes negative) | Checked Int64; stored-price overflow rejected | two trades, three companies |
| ECON-D024 | `DivideByZeroException` / NaN share | Zero real sales/future share | two zero-score cases |

**ECON-F002.** All 71 bundled companies are undersupplied at creation.
Trend-neutral unit prices run from 2,975 to 825,507 per 100 shares. At
15,000,000,000 cash the MAX purchase product exceeds Int32 for **61**
companies. Company 3872 overflows only once the commission is added, so
**62** source spends wrap. The smallest capital whose MAX purchase crosses Int32
is **2,169,176,146** (company 5405).

## Owner questions (settled 5 December 2026 for P8-11)

The owner settled both questions as recommended: ECON-Q001 as **ECON-D035** and
ECON-Q002 as **ECON-D036**. This signed record keeps them as they stood. The decided
traces are a separate checked record, [economy-bank-decisions.json](economy-bank-decisions.json),
derived by this oracle's `decided` mode; see the [bank domain](parity-economy-bank.md).

Deriving the corrected traces exposed two bank issues the P8-01 register does not
settle. The adapted literals apply the decisions **as worded**. They keep source
behavior where no decision exists, so neither question is silently corrected.

- **ECON-Q001 — full repayment under ECON-D011.** Removing the closing loan
  before recalculating, then keeping `BankModule.repay`'s `_totalDebt -= amount`,
  subtracts the repayment twice. A sole loan repaid in full leaves `totalDebt`
  at −619,462. That pushes the ECON-D012 limit to 5,000,619,462 and the ECON-D005
  liabilities to −619,462 (`bank-loan-partial-then-full`; the source leaves
  30,486). *Recommendation:* when a repayment closes the loan, take the totals
  from the recalculation only.
- **ECON-Q002 — due callbacks survive early termination.** `FloatingAsset`
  registers its due one-shot once and nothing unregisters it. A loan repaid in
  full is charged corpus + interest again at its original due date (640,217 at
  Y2-04-03). An early-cancelled deposit renews silently every term. A deposit
  set to cancel at maturity and then cancelled now pays out twice
  (`bank-deposit-double-payout`). ECON-D016 cancels only the warning.
  *Recommendation:* classify as an obvious defect under ECON-POLICY-001 and
  cancel the due callback with the instrument, as ECON-D016/D029/D030 already do
  for warnings and owner removal.

## Retained source observations

These are source behavior, retained under ECON-POLICY-001. They are pinned so
that a plausible correction cannot slip in unreviewed:

- The 1-year loan rate is the binary64 value `0.049999999999999996`. A
  1,000,000 loan therefore owes 49,999, not 50,000. ECON-D013's integer
  intermediates mean C# double evaluation in source order with truncating casts,
  not decimal arithmetic. SCN-027's 100,000 vectors are unaffected.
- A partial repayment moves the interest share into `_interestFixedEx`, and
  `amountToday` adds it back. An early full repayment therefore pays it;
  `onDue` subtracts it.
- The first stadium fixture is on the day of the first 08:00 after the build
  time, once a Sunday–Thursday build is moved forward to Friday (Saturday stays).
  That is usually Saturday, but Friday when built on Friday before 08:00 and
  Sunday when built on Saturday after 08:00. A December-built stadium plays in
  January; only games played in December jump 91 days.
- Every effect of an event action enumerates its random target again, so one
  action can hit two companies (`flow-s008`). Trends progress eight times a day,
  although `UpdateTimesInADay` says six.
- `eventSpans` fills slots 1–6 from the last term backwards, so the bundled list
  equals the default and slot 7 keeps 1. Frequencies 2 and 7 have no bundled
  events.
- The first daily and monthly stock candles keep low 0 from their zero
  initialization. This is source behavior; the port opens them at the opening
  price (ECON-D040, P8-16).
- `upkeep-remove` recorded stadium removal as free. `PThreeDimStructure.remove`
  spends 500,000 × 10 × 6 = 30,000,000 under Subsidiaries; P8-17 corrected the
  fixture's source and adapted bookings and its oracle (finding ECON-F006).
- An unknown stored genre ID is a null element in the source getter, not the
  default list. The port's fallback is the ECON-D004 plan adaptation.

## Random contracts and scenarios

Six random contracts name every draw for `subsidiaries`, `time-length`,
`stock-economy`, `stock-effects`, `stock-tables` and `stadium`. Each gives the
exclusive bounds, the order and the no-draw paths (preview, cancel, rejection,
owned or listed companies, decay, rename, removal). Each case's `random` trace
lists `{stream, bound, value}` in consumption order. The traces assert no seeded
equivalence to unsaved desktop `System.Random` state.

EXAV-SCN-025–029 keep their original expected hashes and gain concrete fixture
links. SCN-025's debt half stays API-only (ECON-D005) and SCN-026 contributes
only its P8 ledger part. EXAV-SCN-D02 and D04 are bound to the source/adapted
bank totals, the binary64 interest and the Int32 trade vectors.

## Verification and reproduction

```sh
python3 scripts/economy-fixtures.py --check
python3 scripts/economy-fixtures.py --check --source-root /path/to/freetrain-exav-archive
python3 -m unittest discover -s scripts/tests -p test_economy_fixtures.py -v
```

Fresh verification on 3 December: offline and original-Git archive checks pass
for 364 cases, 79 files and 170 anchors; all **18 new oracle regressions** pass.
The full Python suite and the P8-01 review are recorded with the commands, logs
and hashes under `tmp/p8-02-*`, including `p8-02-validation.json` and the
authoring worksheet. No economy runtime, browser, native, optional or P8-exit
credit is claimed.

**P8-14 consumption (5 December).** `StockEconomyTests` runs every stock trend,
creation, bundled company, accounting, effect, table, event-flow, event-schedule and
log case through production `StockEconomy` with its literal draws; the P8-04 stock
schedule cases now run the production consumer. Beyond these source fixtures,
[economy-stock-traces.json](economy-stock-traces.json) records two seeded
year traces across April, re-derived by the independent
`scripts/economy-stock-traces.py` (it imports this oracle's arithmetic and data only).
See the [stock simulation](parity-economy-stock-simulation.md).

**P8-18 consumption (6 December).** The two stadium season cases keep their production
witness in `EconomySchedulerTests`. For `season-built-december`, production's fixtures
after each game now equal the corrected ECON-D034 list. That list is recorded beside
the source `futureGames` list in
[economy-stadium-traces.json](economy-stadium-traces.json) (`p802December`).
The same record holds three seeded multi-season traces, re-derived by the independent
`scripts/economy-stadium-traces.py`. That script imports this oracle's `first_fixtures`,
`play`, opponent table and calendar. The traces are replayed on a real stadium in the
live session. See the [stadium seasons](parity-economy-season.md).
