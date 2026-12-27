# P8-01 economy/plugin source contract — 2 December 2026

**Complete at source-specification scope.** The reviewed authority is stable ExAV
2.1.1.12/V2, Git `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, SVN r115, `trunk/`.
This slice changes no production code, Save11/protocol13, content identity, limits
or shipped EN/JA text. P8-02 owns independent fixtures; P8-03 onward owns
implementation. Economy gameplay and P8 phase acceptance remain open.

The [source contract](parity/economy-review.json) pins original Git blobs, exact
line/symbol excerpts, declarations, controls, bundled stock data, random streams,
clock registrations, booking calls, five dependency chains and 32 decisions. The
[translation review](parity/economy-localization-review.json) retains stable
Japanese literals, manifest/data text and historical English donor provenance with
explicit classifications. The checker reads pinned Git objects; no desktop
assembly or serialized object is loaded.

## Owner porting policy (ECON-POLICY-001)

On 2 December 2026 the owner directed that P8 port ExAV business logic **as closely
as possible**. Only an **obvious bug** or an **order-of-magnitude mismatch** is
adapted for this project, and the implementing code carries a **comment recording
the ExAV discrepancy**. Ambiguous quirks stay source-faithful. For P8 work this
replaces P7's "no newly authorized semantic correction" stance.

Each decision therefore has one of four statuses:

| Status | Meaning |
| --- | --- |
| Retain | Port the stable behavior as is, quirks included. |
| Plan adaptation | An already-authorized deterministic-session, atomic-publication, authority or presentation rule. Gameplay outcomes match the source. |
| Approved adaptation | An adaptation the port plan already approved: the computed balance sheet. |
| **Correction** | ECON-POLICY-001: obvious defect or scale mismatch. The record states the ExAV discrepancy and the code comment the implementing slice must leave. |

Eight decisions are corrections: ECON-D005, D010, D011, D012, D014, D016, D019 and
D024. Three judgment calls were kept source-faithful on purpose: stock trading has
no hour gate (ECON-D018), early full loan repayment pays no accrued interest
(ECON-D013), and half-voxel owners can trade their own subsidiary (ECON-D008).

## Exact scope denominator

The review covers **79 source/manifest/data/project files, 24 inert resources,
10 operations, 325 lexical control/action records, 13 P8-assigned declarations,
122 data records, 6 random streams, 15 clock registrations and 13 booking calls**.
It binds 898 source literals and 141 manifest/data text records. These are
overlapping source inventories, not additive gameplay counts. Every record names
its implementing or cross-phase owner. The P0 records remain immutable; this is
their consuming overlay.

| P8-assigned declaration | Count | Consumer / disposition |
| --- | ---: | --- |
| `accountGenre` | 5 | System 鉄道/バス/子会社/その他 plus the stadium's サッカーチーム `{2669F15B…}`. Closed bundled set; no optional pack declares a genre (ECON-D002). |
| `dockingContent` | 4 | Sales report and subsidiary market (system), bankbook (bank), holdings (stock). |
| `menu` | 2 | Bank counter and stock market entry points with their `<settings>`. |
| `specialStructure` / `anonymous` | 1 + 1 | Stadium picker and structure (330,000,000, capacity 40,000, 10×6×2). Anonymous so development never builds it. |

| Workflow family | Controls | Operation |
| --- | ---: | --- |
| `accounting`, `account-genres` | 26 + 7 | `reports` |
| `account-history` | 46 | `histories` |
| `balance-sheet` | 2 | `balance-sheet` |
| `subsidiaries` | 24 | `subsidiary-market` |
| `bank`, `bankbook` | 74 + 7 | `bank` |
| `stocks`, `holdings`, `stock-number`, `stock-chart` | 20 + 7 + 40 + 10 | `stocks` |
| `stadium` | 21 | `stadium` |
| `options` | 7 of 31 | `bankruptcy` (bankruptcy tab and the dialog OK) |
| `options` (24), `native-graphics`, `appearance` | 34 | `options-boundary`, owned by P1/P9, not P8 |

Bundled stock data, loaded in manifest order: **39 business types, 71 companies and
9 events** (Shift_JIS; commented examples excluded). `sample.xml` (one type, two
companies) is commented out of the manifest and is inert source-only data.
P8-13 prepares these records into the bundled catalog
([stock market content](web-parity-economy-stock-content.md)).

## Callers, lifecycle and accounting

**Ledger.** `AccountManager` starts at 15,000,000,000. `transact()` subtracts and,
while cash is negative, shows the bankruptcy message and adds the configured
increment; rescues never enter genre history. P8 adds callers to the delivered
`ConstructionAccounts` journal and `AccountHistory.HistoryAt`; there is no parallel
ledger. The existing P4–P7 production callers (17 simulation files) are read, not
changed.

**Debts.** Core `Debt` has no constructor caller anywhere in the pinned tree and
`FloatingAsset`'s `addDebt` is commented out, so `AccountManager.totalDebts` is
always 0 in ExAV. The bank keeps its own loan/deposit ledger. The debt half of
EXAV-SCN-025 is therefore API-only; the summary and counter liabilities read the
bank total instead (ECON-D005).

| Source booking | Genre | Call |
| --- | --- | --- |
| Subsidiary buy / sell | 子会社 `{2A666F1A…}` | spend / earn current market price |
| Loan opened / repaid / due | その他 `{C0A9ABA5…}` | earn principal / spend repayment / spend principal+interest−fixed interest |
| Deposit opened / cancelled or matured | その他 | spend principal / earn amountToday or amountDue |
| Stock buy / sell | その他 | spend amount×price+commission / earn amount×price−commission |
| Stadium completed | サッカーチーム `{2669F15B…}` | spend 330,000,000 |
| Reinforce / PR | サッカーチーム | spend 10,000,000 each, even at 100 |
| Game day | サッカーチーム | spend capacity×1,000, then earn audience×2,000 |

**Random streams.** Process statics become the reserved saved world streams:
`subsidiaries` (listing draw), the existing `time-length` (repricing delay),
`stock-economy` (the saved `Economy._random`), `stock-effects` (`SingleEffect`
static), `stock-tables` (`RandomTable` static) and `stadium` (`Const.rnd`). The
`subsidiaries` draw falls between repricing and the `time-length` reschedule inside
P7's `citySubsidiaryReprice`, so P7 traces are rebased at P8-09 (ECON-D009).

**Clock registrations.** State-changing: subsidiary repricing, loan due and 30-day
warning, deposit due/renewal, stock 6-hourly major (01:00) and minor (04:00)
updates, stadium 30-day decay, new-year chain, game dates, 28-day record timeouts
and the +1 h/+3 h audience phases. The bank and stock status timers (00:00, open,
close) only notify windows; the port derives status from the clock instead of
saving them (ECON-D030). Account rollover stays lazy.

## Decision register

The detailed records in the [review](parity/economy-review.json) bind source
symbols, dispositions, owners and acceptance conditions. Corrections also carry
`exavDiscrepancy` and the required `codeComment` text.

| Decision | Status | Owner | Disposition |
| --- | --- | --- | --- |
| ECON-D001 | Retain | P8-03–05 | Reuse ConstructionAccounts (closed-form rescue, journal, lazy history). P8 adds callers only: one entry per source spend/earn call in source order and genre, zero amounts included, no-booking distinct, same-revision grouping for one command. Existing P4-P7 callers are read, not changed. |
| ECON-D002 | Plan adaptation | P8-03–06 | Keep a closed bundled set and append the team genre fifth (Rail, Road, Subsidiaries, Others, SoccerTeam) keyed by source GUID. The 4-to-5 history change is a reviewed save/protocol contract change in P8-03 with P7 continuation traces rebased. A future optional genre needs its own contract decision. |
| ECON-D003 | Retain | P8-06–07 | Expose the delivered AccountRecorder/HistoryAt values unchanged. A recorder created lazily on first use is equivalent because zero recorders roll to zero. Balance = sales - expenditures, possibly negative. |
| ECON-D004 | Plan adaptation | P8-06–07 | Every category is always shown (owner direction 27 December 2026; until then the shown categories were a per-browser, per-panel local preference). Fonts use the existing local presentation settings. Graph is not shipped (no invented chart). Close is the panel's ordinary close affordance, not a port of the dead menu item. |
| ECON-D005 | **Correction** | P8-03–06/P8-11–12 | Those displays read the bank outstanding-loan total (the ECON-D011-corrected totalDebt) when the bank module is bundled. Core Debt is API-only: no port ledger or callback; the debt half of EXAV-SCN-025 is API-only source evidence. |
| ECON-D006 | Plan adaptation | P8-03–05/P8-08/P1/P9 | The increment is a shared world rule: Owner-only atomic setting (EconomicSettings.BankruptcyIncrement) admitting exactly the three offered values; it affects later bookings only. The message flag is a per-client preference; the per-iteration modal message becomes one notification per booking naming the rescue count. Other ConfigDialog and appearance controls stay P1/P9. |
| ECON-D007 | Approved adaptation | P8-21 | Computed read-only sheet: assets = cash + deposits at amountToday + securities at assessed value (unit price x units held) + owned subsidiaries at current market price + owned land parcels at current sale value; liabilities = outstanding loans at amountToday; net = assets - liabilities. Rail, stations, trains and other untradable structures are excluded (no source valuation). Sample literals are never shown. Any extra line needs a new decision. |
| ECON-D008 | Retain | P8-09–10 | Buy/sell toggle P7 CityStructure.Owned for commercial and variable owners (development protection follows). Half owners keep protection and store subsidiary ownership separately, so they can be listed, bought and sold as in source. FIFO revalidates listing/ownership and the reviewed price; an intervening repricing needs a fresh review. Spending may trigger bankruptcy rescues. |
| ECON-D009 | Plan adaptation | P8-09–10 | The process-static generator becomes the saved `subsidiaries` stream, drawn only on the unowned-unlisted branch, between repricing and the `time-length` reschedule inside P7's citySubsidiaryReprice callback. P7 continuation traces are rebased at P8-09 with this rationale. Lists show newest listing first, structure ID breaking ties. |
| ECON-D010 | **Correction** | P8-09–10 | From P8-09, when the price becomes tradable: assign `price = structurePrice + totalLandValue + 10*profit`. This supersedes CITY-D015's accumulation clause; P7 consumers (development replacement, land-buy reclaim value, half entity value) read the corrected price, and traces are rebased together with ECON-D009. |
| ECON-D011 | **Correction** | P8-11–12 | Sum deposits for totalDeposit and remove before recalculating for both. Keep the source arithmetic otherwise (amountDue sums at recalculation, principal/repayment increments in between). EXAV-SCN-028 stays a source fixture; the port expects totalDeposit 100,250 there. |
| ECON-D012 | **Correction** | P8-11–12 | Limit = 5,000,000,000 - totalDebt (the same x1000 as initial cash). MAX fill, over-limit clamp with message and v <= 0 no-op are retained. |
| ECON-D013 | Retain | P8-11–12 | Retain (EXAV-SCN-D04) with exact integer intermediates; 364/730-day terms remain API-only fixture vectors. A conversion outside Int64 rejects the command atomically (unreachable with bundled limits). |
| ECON-D014 | **Correction** | P8-11–12 | Authoritative gate at FIFO execution for borrow/repay/deposit/cancel = status OPEN; the 17:xx admission is the off-by-one corrected to status. Checking at execution rather than at window opening is the existing revalidation rule. A closed counter shows its status and next opening time; no server-side UI timer. Due, renewal and warning timers run regardless of hours. |
| ECON-D015 | Retain | P8-11–12 | Content-bound constants read from the bundled manifest, not world settings; same precedence and clamps. |
| ECON-D016 | **Correction** | P8-11–12 | Notify the company at due-30 days when the loan is still outstanding; repaying or due cancels the warning callback with the loan. |
| ECON-D017 | Retain | P8-11–12 | Same bookings, genre (Others) and order; one counter submission is one atomic command with per-call bookings in source order. |
| ECON-D018 | Retain | P8-13–16 | Trades are admitted at any game time (Observer restriction and FIFO price/quantity/cash revalidation still apply); the status is informational. Judged not an obvious defect: the bank's explicit gate shows the authors could gate, and the stock form did not. |
| ECON-D019 | **Correction** | P8-13–16 | 64-bit checked intermediates: commission floor(price*n/100); totals amount*price +/- commission; impact floor(price*amount/numTotal); stored Int32 fields narrow with a check that rejects the command atomically. Normal-range SCN-029 values are unchanged. |
| ECON-D020 | Plan adaptation | P8-13–16 | Saved per-world streams `stock-economy`, `stock-effects`, `stock-tables`, created with the world. Creation draw order: businessTrend (Next2D(500), Next2D(500), velocity), then 8 x Next(eventSpan[i]) (Next(0) still consumes a sample), then each business type in typelist order (two Next2D plus velocity); companies draw nothing. Every enumeration and index uses declaration order. Next2D draws its two samples in source order. |
| ECON-D021 | Retain | P8-13–16 | Content-bound constants and data imported in that order with identities preserved; sample.xml is inert source-only data; debug false. |
| ECON-D022 | Retain | P8-13–16 | Not ported (source-only, no reachable caller); a future caller needs its own decision. Content whose trend steps would be zero is rejected at import; no bundled record reaches it. |
| ECON-D023 | Retain | P8-13–16 | Same schedule, order and arithmetic; the economy exists from world creation so the day-of-month seed is retained. No player-visible event news and no dividend booking are invented. |
| ECON-D024 | **Correction** | P8-13–16 | A business type with zero total score gives its companies zero real sales and zero future share (no exception). Unreachable with bundled data in practice. |
| ECON-D025 | Retain | P8-13–16 | Same data and arithmetic; the native chart adapts to the existing panels (presentation). |
| ECON-D026 | Retain | P8-17–20 | Same legality, completion-time booking, protection and free removal; reuse P7 construction lifecycle. |
| ECON-D027 | Retain | P8-17–20 | Same schedule; the port computes the 08:00-relative offset from elapsed minutes, not absolute minutes. |
| ECON-D028 | Retain | P8-17–20 | Same arithmetic, clamps, bookings and draw order on the saved `stadium` stream: attendance, two scores, win check (non-draw only), opponent. |
| ECON-D029 | Plan adaptation | P8-17–20 | Removal cancels every stadium-owned callback in the same successor. `stadium` is a saved world stream. Empty names display the localized contribution name; existing name limits apply. Panels never pause time. |
| ECON-D030 | Plan adaptation | P8-03–05/P8-09–20 | Durable typed FIFO callbacks only for the state-changing timers; status is derived from the clock (no callback); history rollover stays lazy (HistoryAt). Owner removal cancels its callbacks in the same successor. |
| ECON-D031 | Plan adaptation | P8-08–20 | Transactions (subsidiary buy/sell, bank, stock, stadium build/remove/reinforce/PR/rename) require a mutating role; Observers are read-only; the bankruptcy increment is Owner-only. Quotes are revalidated at FIFO; preview and cancel make no booking, mutation or draw; panels never pause shared time; receipts deduplicate. |
| ECON-D032 | Retain | P8-03–06/P8-11–16 | Use the reviewed raw-amount display mapping; no unit scaling or currency conversion. |

### Corrections and their required code comments

| Decision | ExAV discrepancy | Adapted behavior |
| --- | --- | --- |
| ECON-D005 | Summary 借入 and counter 負債総額 always show 0 with loans outstanding. | Show the bank outstanding-loan total. |
| ECON-D010 | Subsidiary list price accumulates (`price +=`) every 14–28 days without bound (≈17× per game year). | Assign the current valuation. Supersedes CITY-D015's accumulation clause from P8-09. |
| ECON-D011 | Bank recalculation totals deposits from the debt list (EXAV-SCN-D02) and keeps a closed loan in the total. | Sum deposits; remove before recalculating. |
| ECON-D012 | Loan limit 5,000,000 kept after ExAV scaled starting cash ×1000 (original: 15,000,000 cash, same limit). | 5,000,000,000 − total debt. |
| ECON-D014 | Counter opens during 17:00–17:59 although status says closed. | Gate on status (09:00 ≤ time < 17:00, weekdays) at execution. |
| ECON-D016 | 30-day loan warning never fires (`canceled` starts true). | Warn while the loan is outstanding. |
| ECON-D019 | Int32 trade totals/commission/price impact wrap on large trades. | Checked Int64 intermediates. |
| ECON-D024 | Zero business-type score throws in company accounting. | Zero sales/share. |

## Addendum: ECON-D033 money limit (3 December 2026)

The owner directed this correction after P8-01 was signed. The pinned review
JSON is unchanged, so ECON-D033 lives here and in the code it governs.

| Decision | Status | ExAV discrepancy | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D033 | **Correction** (ECON-POLICY-001) | Cash is a `long`, but ExAV builds with `CheckForOverflowUnderflow=false`. Earning past Int64 wraps cash negative, and `AccountManager.transact` then adds the bankruptcy increment about 10^9 times, each with a modal message. | Money stays within signed Int64. A booking that would push cash, the rescue total or genre history past that range throws `MoneyLimitException` and changes nothing. Commands and previews report `moneyLimit`, with one EN/JA message that names the maximum. A scheduled booking rolls its minute back and halts with `haltReason` `moneyLimit`. Commands still run while halted, so players can spend before Run. |

Cash was already 64-bit end to end: the port ledger uses checked `long`, the wire
sends decimal strings, and the client formats with `BigInt`. No type or save change
was needed, and protocol 13 gains only additive enum values. Spending never hits the
limit, because rescues keep cash representable. Earnings and history totals can.
The code comment sits on `MoneyLimitException` in `ConstructionAccounting.cs`.

Genre history folds lazily, so a history-total overflow surfaces at journal
compaction or at `HistoryAt` rather than at the booking that caused it. P8-03,
which extends the ledger, and P8-06, whose reports read `HistoryAt`, must refuse
it at booking time. Reports must never throw.

## Addendum: P8-03 delivery (3 December 2026)

The [economy state contract](web-parity-economy-state.md) delivers ECON-D002 (fifth
genre, Save12/protocol14) and the ECON-D033 follow-up above: a booking whose genre
history would leave Int64 is now refused at booking, so `HistoryAt` never throws.
It also adds `ConstructionAccounts.Post` for ordered spend/earn calls (ECON-D001).
The detached state can represent ECON-Q001/Q002 either way. It also resolves the
new **ECON-Q003** as owner-directed correction **ECON-D034**.

| Decision | Status | ExAV discrepancy | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D034 | **Correction** (ECON-POLICY-001) | `StadiumStructure.playGame` asserts that the played game is first, then `futureGames.RemoveAt(0)`. Release builds skip the assertion. After the +91-day December reschedule a December-built stadium's list leaves date order, so it removes the wrong fixture: played games stay listed and pending ones disappear (callbacks still fire). | Remove the played game. Fixtures are derived as the unplayed games in scheduling order; the code comment is on `StadiumState.Future`. |

## Addendum: P8-04 delivery (4 December 2026)

The [scheduler contract](web-parity-economy-scheduler.md) registers every
state-changing callback with its source timing and runs them in one detached minute.
It adds `RandomEx.Next2D`/`NextDouble2D` (ECON-D022 keeps `Next2DExt` unported), named
operations and receipts for every source booking, and teardown in the removing
successor (ECON-D029/D030). It ships stadium, bank-timer and subsidiary
market-selection consumers; stock updates wait for P8-13/14 content.

No new decision is added. ECON-Q001/Q002 remain open: a due callback on a closed
instrument refuses the minute until the owner settles ECON-Q002, which must happen
before P8-11.

## Addendum: P8-09 delivery (4 December 2026)

The [subsidiary market](web-parity-economy-subsidiaries.md) applies ECON-D008, D009
and D010 in production. ECON-D010 assigns the current valuation in
`CityValuation.Reprice` (code comment at the site), superseding CITY-D015's
accumulation. A city world without economy state is the empty market (source
`SubsidiaryMarket.theInstance` creates the market on first use), so the listing draw
runs in every city world and the P7 traces are rebased as recorded there. No new
decision is added.

## Addendum: P8-11 owner decisions (5 December 2026)

The owner settled ECON-Q001 and ECON-Q002 before P8-11, as recommended, as
owner-directed corrections under ECON-POLICY-001. The pinned review JSON and the
signed P8-02 fixtures are unchanged. The decisions, their fixtures and the decided
traces live in [economy-bank-decisions.json](parity/economy-bank-decisions.json) and in
the code they govern. The [bank domain](web-parity-economy-bank.md) applies them,
together with ECON-D011 to D017.

| Decision | Status | ExAV discrepancy | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D035 (was ECON-Q001) | **Correction** (ECON-POLICY-001) | `BankModule.repay` subtracts the payment from `_totalDebt` after `DebtEx.Repay` closed the loan and `Cancel` recalculated. Under ECON-D011 the closing payment is subtracted twice: a sole loan repaid in full leaves totalDebt at minus the payment. | A closing repayment takes the totals from the recalculation only; partial repayments keep the decrement. Code comment: `BankCounter.RepayOne`. |
| ECON-D036 (was ECON-Q002) | **Correction** (ECON-POLICY-001) | `FloatingAsset`'s due one-shot is never unregistered, so a repaid loan is charged again, a cancelled deposit renews silently, and a deposit marked to cancel at maturity and then cancelled pays out twice. | Closing an instrument removes it with its due callback; no closed instrument is retained, so the graph rejects `closed`. Code comment: `BankCounter.Close`. |

P8-11 also records finding **ECON-F003**. In source arithmetic, a large late partial
repayment can drive a loan's principal to zero or below, and its due would then spend
a negative amount. The port refuses that payment atomically, while a full repayment is
always admitted. This guards an unrepresentable state; it is not a new decision. It is
flagged for owner review.

## Addendum: P8-13 owner decisions (5 December 2026)

Two owner decisions came with the [stock market content](web-parity-economy-stock-content.md):

- **ECON-T007.** English shows the stock market's fictional company names romanized,
  with company types translated and readings that avoid real-brand homophones where
  the kanji allow it. Japanese shows the source names. Real-brand references, including readings that
  match real trademarks, are to be removed after parity (POST-BRANDS).
- **ECON-T008 (relaxes ECON-D023).** Invented player-visible news is now allowed, but
  each news design needs the owner's approval before it is implemented. ECON-D023's
  schedule, arithmetic and "no dividend booking" stay as they are. Only its "no
  invented event news" clause is relaxed. The pinned review JSON is unchanged.

## Addendum: P8-14 activation and a corrected observation (5 December 2026)

The [stock economy simulation](web-parity-economy-stock-simulation.md) records one plan
adaptation. It is not a correction of ExAV behavior, and the pinned review JSON is
unchanged.

| Decision | Status | ExAV behavior | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D037 | Plan adaptation | `StockCompanyModule.onNewWorld` creates the market with every world, seeds the event dates from the day of month and registers the six-hourly updates, whose first delay can be zero or negative when created inside a slot hour. | A mixed world whose profile carries the stock content opens its market on its first advanced minute (as CITY-D024 activates development), on the frozen successor, as its own world revision. Event dates are seeded from the elapsed day + 1, which equals the source seed at world start; a clock before the 08:00 start seeds from day 1. A non-positive first delay takes the next slot. A world run from 08:00 opens exactly as ExAV's does. Code comments: `MixedSessionState.ActivateStocks`, `StockEconomy.SeedEvents`, `StockMarketSchedule.FirstDelays`. |

**Corrected observation.** P8-03 recorded that a reload leaves `_properPriceU` at 0, so
the price collapses until month start. In fact `StockCompanyModule.onNewWorld` also runs
on load and ends with `Economy.runEconomy()`, which re-accounts every company: proper
prices are recomputed and company trends re-aimed from the loaded price. The port keeps
exact continuation instead (the existing round-trip rule) and neither collapses nor
re-accounts at load.

## Addendum: P8-15 trade revalidation finding (5 December 2026)

[Stock trading](web-parity-economy-stock-trading.md) applies ECON-D018, D019 and D025
and adds no decision. The pinned review JSON is unchanged. It records one finding,
flagged for owner review:

**ECON-F004.** ECON-D018 keeps "FIFO price/quantity/cash revalidation" (P8-16: ECON-D038 adds an hours gate; ECON-F004 settled as below). The only cash
bound in ExAV is the buy editor's MAX (`calcBuyableStocks`: 99% of cash in whole units,
capped by the float). `NumberEditEx` applies `numberMax` to its `+` and MAX buttons but
not to typed digits, and `StockData.buy` checks no cash, so in ExAV a typed purchase can
exceed the MAX and spend into bankruptcy rescues. The port reads the cash revalidation
as the MAX with the current cash: a larger purchase is refused atomically
(`StockTrading.Trade`), and a MAX purchase never needs a rescue.

## Addendum: P8-16 owner decisions (5 December 2026)

The owner decided three questions before the [stock market panels](web-parity-economy-stock-panels.md)
and corrected one finding (ECON-F005, as ECON-D040) after it.
The pinned review JSON is unchanged; the decisions live here and in the code they govern.

| Decision | Status | ExAV behavior | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D038 (corrects ECON-D018) | **Correction** (owner-directed) | `StockMarketForm` trades at any game time; the market status is only a label. | Trades are admitted only while the market is open (weekdays 09:00–17:00), as the bank is; closed or holiday trades are `operationUnavailable`, and the `company` quote carries that reason, so a review held across the close is `staleRevision`. Code comments: `StockTrading.Trade`, `StockMarketSchedule.Status`. |
| ECON-D039 (approves a design under ECON-T008) | Plan adaptation | `EventManager.update` writes each fired event's message to Debug output only. | The newest 16 fired events are saved (Save 14/protocol 17) with their minute and per-action description key and target-name tokens; the Stock market panel lists them newest first, and an event naming a held company or the economy is one non-blocking notice on every peer. Code comments: `StockNews`, `Market.Report`. |
| ECON-D040 (settles ECON-F005; amends ECON-D025 at creation only) | **Correction** (owner-directed) | `StockData` creates today's candle and every `StockPriceLogger` slot as `StockPrice(0)`, so the market's first day and first month open at 0 and reach down to 0 (on the monthly chart for 31 months), and the first day's 前日比 is the whole price. | Every price slot opens at the previous value. After `runEconomy` at creation, today and all 31 daily and 31 monthly slots hold the opening per-share price, so pre-market periods show flat and the first day's 前日比 is against the opening price. Later slots already open at today's close. Rollover and `priceChange` arithmetic are unchanged. No format change (Save 14 not yet released). Code comments: `StockEconomy.Company.OpenLog`, `scripts/economy-stock-traces.py`, `lib/stock-market.ts`. |

**ECON-F004** is settled: the port keeps refusing a purchase above the MAX, and the
browser clamps typed units to it. Finding **ECON-F005** (ExAV's zero-initialized
price log) is settled as ECON-D040 above.

## Cross-phase dependency handoff

Consume [P7's city handoff](web-parity-p8-city-handoff.md) as delivered:
`CitySubsidiary`/`CityValuation` repricing, `CityStructure.Owned`, `LandTrading`,
`ConstructionAccounts`, `AccountHistory.HistoryAt`, station scores and the
controlled-only special provider. P8 changes P7 behavior in exactly two recorded
places, both at P8-09: the `subsidiaries` listing draw (ECON-D009) and the
assignment correction (ECON-D010). Buying or selling a commercial or variable
subsidiary toggles `Owned`, which is the source's development protection
(ECON-D008). The stadium replaces the controlled provider with the real
`city-stadium` producer; the controlled provider is never relabelled.

The fifth genre changes the history arrays and is a reviewed save/protocol change in
P8-03 (ECON-F003). P9 keeps final action-map/manual closure and the city/economy help
chapter; P10 desktop economy imports and timer migration; P11 soak, year-scale
capacity and every earlier measured miss. No format or limit increase is implied
by this review.

## Operation and MAN/DEV bindings

These rows are reciprocal with the [action overlay](web-parity-actions.md#p8-01-economy-workflow-bindings)
and [manual reconciliation](web-parity-manual.md#p8-01-economy-source-reconciliation).
DEV-P42 and DEV-D06 are bound so that their proposal-only economics stay excluded;
alpha-branch multipliers (ALPHA-05/06/07) are not stable rules.

| Operation | Requirements | Owner | Controls / source contract |
| --- | --- | --- | --- |
| `ledger` | MAN-A10, MAN-E09, MAN-A20, DEV-A05, DEV-A06, DEV-P16, DEV-P42, DEV-D06, EXAV-02, EXAV-04, EXAV-11, EXAV-12, EXAV-D01 | P8-03/P8-04/P8-05 | No player control of its own; every P8 transaction books through it and every report/inspector reads it. |
| `reports` | MAN-M02, MAN-W10, MAN-A13, MAN-E04, EXAV-14 | P8-06 | Sales report: cash and debts lines; six period tabs (today, yesterday, this month, last month, this year, last year); per-genre sales/expenditure/balance rows; genre display editor (available/selected lists, OK/Cancel); local font; history window launchers. |
| `histories` | MAN-A13, MAN-E04, EXAV-14 | P8-07 | 30-day and 12-month history tables; Sales/Expenditures/Balance selector; genre display editor; local font. |
| `bankruptcy` | MAN-E16, MAN-A20, EXAV-02, EXAV-D01 | P8-08 | Owner-only shared bankruptcy increment (10,000,000,000 / 100,000,000,000 / 1,000,000,000,000); local show-message preference; bankruptcy notification. |
| `balance-sheet` | MAN-A20, MAN-E04 | P8-21 | Balance-sheet view: computed assets (cash, deposits, securities, subsidiaries, owned land), liabilities (bank loans) and net position; no editing. |
| `subsidiary-market` | MAN-A20, MAN-E04, EXAV-07, EXAV-15 | P8-09/P8-10 | Own/other-company toggle; listing (name, valuation, profit, sales, cost); Go to; Buy/Sell with quote review and Confirm/Cancel. |
| `bank` | MAN-A20, EXAV-02, EXAV-15, EXAV-D01 | P8-11/P8-12 | Counter: borrow (1/3/5 years, MAX, amount), repay (selected loans, MAX), fixed deposit (1/3/5 years, 95/75/50/25%), cancel now / at maturity; rate and interest displays; cash and liabilities. Bankbook: loans and deposits list, status (open/closed/holiday), counter call. |
| `stocks` | MAN-A20, EXAV-15, EXAV-D01 | P8-13/P8-14/P8-15/P8-16 | Market list and selected company; buy/sell number editors (units of 100 shares) with commission and total; daily/monthly price chart; holdings list with assessed value and gain; market status. |
| `stadium` | MAN-M05, MAN-A20, DEV-P15, EXAV-06, EXAV-15 | P8-17/P8-18/P8-19/P8-20 | Special-structure picker; placement/removal on flat ground; property dialog: stadium and team names, reinforce and PR (10,000,000 each), season record, past results with score/attendance and upcoming fixtures. |
| `options-boundary` | MAN-E16, EXAV-14 | P1/P9 | Not a P8 control set: message style, names/poles/bounding box/trees, fonts, surface allocation and day/night appearance remain local presentation owned by P1/P9. |

## Addendum: ECON-F006 stadium removal booking (6 December 2026)

P8-17 found that ECON-D026 and the P8-02 `upkeep-remove` fixture misread stadium
removal as free. The pinned review JSON is unchanged; the finding lives here, in the
corrected fixture and in the code it governs.

| Finding | Status | ExAV behavior | Port |
| --- | --- | --- | --- |
| ECON-F006 (corrects the ECON-D026 source reading) | Retain source | `StadiumStructure.remove` calls `base.remove()`; `PThreeDimStructure.remove` spends `STRUCTURE_DESTRUCTION_UNIT_COST * type.size.x * type.size.y` = 500,000 × 10 × 6 = 30,000,000 under `AccountGenre.SUBSIDIARIES`, as for every fixed city structure. | `CityConstruction.RemovalBooking` books the same 30,000,000 Subsidiaries spend when a completed stadium is removed; cancelling a construction site still books nothing. The P8-02 fixture's `source` and `adapted` bookings carry the spend; `economy-fixtures.py`, the fixture digest and the dependent bank/stock record hashes were regenerated. ECON-D029's callback teardown is unchanged. |

ECON-D026's other clauses stand: completion-time booking of the price, protection
(owned, not silently reclaimable) and the PThreeDimStructure legality. See the
[stadium construction](web-parity-economy-stadium-construction.md).

## Addendum: P8-19 stadium properties (6 December 2026)

P8-19 applies ECON-D029/D031 to the property dialog and adds one meaning decision. The
pinned review JSON is unchanged; the decisions live here, in the code comments and in
[`stadium-en.json`](../content/localization/fto-bundled/stadium-en.json).

| Decision | Status | ExAV behavior | Port |
| --- | --- | --- | --- |
| Rename fence (ECON-D029/D031 application) | Plan adaptation | `StadiumPropertyDialog.onOK` assigns both text boxes in a modal dialog while the game waits. | `renameStadium` sends both names, fenced on the confirmed names the draft was edited from (not the owner revision, which game phases advance). A peer's rename or a removal is `staleRevision`. Free, drawless, no journal entry. |
| Name limits (ECON-D029 "existing name limits apply") | Plan adaptation | Any string; `null` until first set. | `StadiumSeason.StadiumName`: trimmed; empty is `null` (shown as the localized contribution name); over 256 characters or a control character is `invalidInput`, never cut. |
| Reinforce/PR presentation | Plan adaptation | The buttons spend at once, even at 100. | Review of the `stadium` quote, then Confirm; the review says the cost is charged at 100. Booking unchanged (P8-05). |
| ECON-T010 (owner decision, refines ECON-T005) | Translation | Opponent names are Japanese parodies of real clubs; the historical English release (original FreeTrain `1f755ca`) had 11 English parodies. | Japanese shows the source names. English shows parodies that use the real city or region consistently: nine consolidated from the historical release (matched by parodied club), nine new owner-chosen names; each entry records its `englishOrigin`. Japanese listed for POST-BRANDS-01. |

See the [stadium properties](web-parity-economy-stadium-properties.md).

## Addendum: P8-21 balance-sheet owner decisions (6 December 2026)

Before approving ECON-D007, the owner asked for it to be compared with ExAV's own
valuation logic. The comparison found two differences, and the owner settled both.
ECON-D007 otherwise stands as the approved definition. The pinned review JSON is
unchanged; the decisions live here and in code comments in `BalanceSheet.cs`.

| Decision | Status | ECON-D007 / ExAV | Adapted behavior |
| --- | --- | --- | --- |
| ECON-D041 (amends ECON-D007) | Owner decision | ECON-D007 valued deposits and loans at each instrument's `amountToday`. ExAV's own aggregates are `BankModule.totalDeposit`/`totalDebt`: running totals rebuilt from `amountDue` at each recalculation. | The sheet uses `BankState.TotalDeposit`/`TotalDebt`, the same totals as the sales report's Borrowings (ECON-D005) and the bank counter. A total that drifts from the instrument list (ECON-D011/D035) is shown as it is, even when negative. |
| ECON-D042 (amends ECON-D007) | Owner decision | ECON-D007 excluded trains as having "no source valuation". ExAV `Train.sell` reimburses `type.price(length) / (useYears + 2)`. | A Trains asset line at `RollingStock.ResaleValue`, 0 without a purchase time. Rail, stations and the stadium remain excluded because they have no sale value. |

The sheet's totals are Int128, so a report never throws (ECON-D033). ECON-T004 holds:
the sample values and the redesign request are not shown. See the
[computed balance sheet](web-parity-economy-balance-sheet.md).

## Verification and reproduction

```sh
python3 scripts/review-economy.py --check
python3 scripts/review-economy.py --source-root /path/to/freetrain-exav-archive --check
python3 -m unittest discover -s scripts/tests -p test_economy_review.py -v
```

Offline verification checks thirteen prerequisite hashes, every declaration and
control against P0, exact XML, resource closure, data-record counts, stream and
callback inventories against the port's reserved stream list, reciprocal
operation/decision/MAN/DEV ownership, five inherited scenario expectations and two
differences, all text/donor records and unshipped scope. It also reads this
repository's history for the original 15,000,000 starting cash and 5,000,000 loan
limit behind ECON-D012. Archive mode additionally verifies original source/resource
bytes, exact line excerpts, literals and bundled data identities, and searches
every pinned C# file for `Debt` constructor callers, `addDebt` callers,
`Next2DExt`/`initParams` callers, a stock-form hour gate, a `canceled = false`
assignment and persistent price-change subscribers. Original-runtime, native and
human acceptance are not established by either check.

Fresh verification on 2 December: original-archive and offline checks pass for 79
reviewed files and 24 resources, including exact bytes, excerpts, bundled data
identities and every whole-tree absence search; all 15 new evidence-integrity tests
pass. The full Python suite records 293 tests: 292 passes and one existing
owner-supplied historical-sample skip. The P7-01 city review (offline and archive),
project boundaries and diff whitespace pass. Commands, results and hashes are kept
under `tmp/p8-01-*`, including `p8-01-validation.json` and the review builder. These
runs establish review integrity only; no browser, .NET economy runtime or P8-02
fixture execution is claimed.
