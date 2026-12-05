# P8-11 bank deposits, loans and interest domain

P8-11 ports the ExAV bank as game rules and authoritative commands: borrowing,
repayment, fixed deposits and their cancellation, with the source rate functions,
the loan limit and the counter's hours. The due, 30-day warning and renewal timers
were delivered by [P8-04](web-parity-economy-scheduler.md) and now close instruments
as the owner decided. The counter and bankbook panels are P8-12. The authority is stable
ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`plugins/jp.co.tripod.chiname.financial.bank/` (`BankModule`, `BankConfig`,
`BankCouterForm`, `FloatingAssets`, `DebtEx`, `FixedDeposit`, `plugin.xml`).

The wire stays **protocol 16** and saves stay **Save 13**. A bank quote subject and four
commands are added to protocol 16, as P8-09 added `tradeSubsidiary`. Snapshot, delta
and save shapes do not change.

## Owner decisions (5 December 2026)

P8-02 left two bank questions open for P8-11. The owner settled both as
owner-directed corrections under ECON-POLICY-001, as recommended. Each has a code
comment at its site.

| Decision | Was | ExAV discrepancy | Port |
| --- | --- | --- | --- |
| ECON-D035 | ECON-Q001 | `BankModule.repay` subtracts the payment from `_totalDebt` after `DebtEx.Repay`, even when the payment closed the loan and `Cancel` had already recalculated. Under ECON-D011 (remove, then recalculate) a closing repayment is therefore subtracted twice. A sole loan repaid in full leaves `totalDebt` at minus the payment (−619,462), which raises the limit above 5,000,000,000 and makes liabilities negative. | A closing repayment takes the totals from the recalculation only. Partial repayments keep the source decrement. Site: `BankCounter.RepayOne`. |
| ECON-D036 | ECON-Q002 | `FloatingAsset` registers its due one-shot once, and `Cancel` never unregisters it. A loan repaid in full is charged principal plus interest again at its original due date (640,217). A deposit cancelled early renews silently every term. A deposit set to cancel at maturity and then cancelled pays out twice. | Every close (full repayment, cancelling now, due) removes the instrument together with its due callback, as ECON-D016/D029/D030 already do for the warning and for owner removal. No closed instrument is retained. Site: `BankCounter.Close`. |

**Format.** P8-03 added `closed` to the bank records so that either answer would fit
without a format change. It stays in the Economy format 1 wire shape. The domain graph
and the browser validator now reject `closed: true`, which no world could have produced:
before P8-11 no command existed that could close an instrument. `TotalDebt` stays
unconstrained state. Partial repayments still decrement it by the payment, which
includes the fixed interest share, so it can still go negative (ECON-D011).

**Fixtures.** The signed P8-02 fixtures are unchanged and still record both questions as
open, with their adapted literals applying ECON-D011 as worded. The decided traces are a
separate checked record,
[economy-bank-decisions.json](parity/economy-bank-decisions.json). The P8-02 oracle
derives it in a `decided` mode that is never used for P8-02 literals.
`scripts/economy-bank-decisions.py --check` re-derives all 11 bank traces and compares
them, and requires that exactly the four owner-question cases differ from P8-02:

| Trace | P8-02 adapted (as worded) | Decided |
| --- | --- | --- |
| `bank-loan-partial-then-full` | totalDebt −619,462 after the full repayment; limit 5,000,619,462; repaid loan charged 640,217 at Y2-04-03 | totalDebt 0; limit 5,000,000,000; no second charge |
| `bank-two-loans-remainder` | totalDebt 599,999 after repaying 1,000,000 + 500,000 | 1,599,999 (recalculated 2,099,999, then −500,000); next MAX borrow 4,998,400,001 |
| `bank-deposit-orphan-renewal` | cancelled deposit renews at Y2 and Y3 | no renewal |
| `bank-deposit-double-payout` | earns 100,000 then 100,250 | earns 100,000 once |

## Rules

| Source | Port |
| --- | --- |
| `BankConfig` from `plugin.xml` `<settings>`: 9–17, debt repayable, deposit cancelable | `BankCounter` constants (ECON-D015), checked against the P8-02 `settings-bundled` case. |
| `status`: HOLIDAY on weekends, OPEN when 9 ≤ hour < 17, else CLOSE | `BankCounter.Status`. National holidays are ignored, as in the source. |
| `ShowBankCounter`: the window opens when `spanToOpen ≤ 0`, which also holds from 17:00 to 17:59 | **ECON-D014**: every transaction requires status OPEN at FIFO execution. The quote shows the next opening (`NextOpening`): now when open, else the next weekday 09:00. No server-side window timer. |
| `GetDebtInterest` / `GetDepositInterest`: whole years of the term, binary64 | `BankTimers.LoanRate`/`DepositRate`, unchanged (ECON-D013). The counter offers 1, 3 and 5 years; other terms are refused. |
| `getDebtLimit`: 5,000,000 − totalDebt | **ECON-D012**: 5,000,000,000 − totalDebt (`DebtLimit`). |
| `btn_loan_max` / `btn_loan_set`: MAX fills the limit; more than the limit is clamped with 限度額一杯まで借り入れます; v ≤ 0 does nothing | `BankCounter.Clamp` for the reviewing client (P8-12). The transaction refuses an amount above the current limit (`operationUnavailable`), so it never borrows a different amount from the one confirmed. |
| `borrow`: new `DebtEx` (due one-shot, earn principal, warning at due − 30 days); `_totalDebt += amount` | `BankCounter.Borrow` → `BankTimers.OpenLoan`. One Others earn (`bankBorrow`). |
| `btn_deposit95/75/50/25`: `liquidAssets × p / 100`; `btn_deposit_set` clamps to cash with 全資金を預金します | `DepositFill`, `Clamp`. The transaction refuses more than current cash. |
| `deposit`: new `FixedDeposit` (due one-shot, minimum rate, spend principal); `_totalDeposit += amount` | `BankCounter.Deposit` → `BankTimers.OpenDeposit`. One Others spend (`bankDeposit`). |
| `btn_repay_set`: `maxRepay` = Σ amountToday of the selection; clamp with 返済額以上の額は支払われません; repay each loan in full while the rest exceeds it, then the remainder | `MaximumRepayment`, `Clamp`, `BankCounter.Repay`, in the given selection order. One Others spend per loan, in one world revision (`bankRepay`). |
| `DebtEx.Repay`: full when amount = amountToday (spend, `Cancel`); otherwise the elapsed-time interest share `amount − amount / (1 + rate × elapsed / YEAR)` moves to `_interestFixedEx` and the rest leaves the principal; then `_totalDebt -= amount` | Same binary64 order and truncating cast. **ECON-D035** for closing payments (above). `amountToday` for a loan is principal + fixed interest before due, since the integer unit quotient is 0. |
| `cancelDeposit(immediately)`: `FixedDeposit.Cancel` earns amountDue once due, else amountToday (whole elapsed years at the one-year minimum rate); delist, then recalculate | `BankCounter.Cancel(…, atMaturity: false)`. One Others earn per deposit (`bankDepositCancel`). **ECON-D036** cancels the due callback. |
| `cancelDeposit(at maturity)`: `CancelAtDue` clears `auto_continue` (no booking, no recalculation) | `Cancel(…, atMaturity: true)`. Marking only already-marked deposits is refused (the source silently repeats the no-op). |
| `recalcTotalAssets`, `onDebtStatusChanged`/`onDepositStatusChanged` | **ECON-D011** (P8-04, unchanged): deposits are summed for the deposit total, and the closing instrument is removed before recalculating. |
| Due, warning and renewal one-shots | P8-04 `BankTimers`, now closing through `BankCounter.Close`. They run regardless of hours (ECON-D014), including on weekends. |

**Finding ECON-F003 (P8-11).** The source's fixed interest share grows with each
partial repayment. A large late partial repayment can therefore reduce the principal
to zero or below. In `DebtEx`, the next due would then spend a negative amount. This
needs more than half the principal repaid in parts, then a payment between
principal × (1 + elapsed rate) and amountToday. The port refuses such a payment
atomically (`operationUnavailable`); repaying the full amountToday is always admitted.
This is a guard against an unrepresentable state, not a semantic change to any
reachable fixture. It is flagged here for owner review.

**Every world has the bank.** ExAV creates `BankModule` in `World.otherObjects` on each
new world. A mixed world without economy state is therefore the empty bank. The bank,
loan and deposit subjects work in it, and the world gains its economy state with its
first transaction, as with the subsidiary market (P8-09).

## Authority

- **Quote.** `POST /api/economy/preview` with subject `bank` and id `1` returns the
  counter: `status` (`open`/`closed`/`holiday`), `nextOpening`, `debtLimit` (the quote
  amount; it may be negative), `totalDebt`, `totalDeposit`, the three terms' binary64
  rates, and every loan and deposit with `amountToday` and `amountDue`. `reason` is
  `operationUnavailable` unless the counter is open. The quote fingerprint is the limit
  and the reason, so another player's loan or repayment, or the 17:00 close, needs a
  fresh review. The next-opening minute and the instrument values are revalidated by
  each transaction instead.
- **Commands.** Each command carries the bank query and joins the FIFO. Observers are
  refused before dispatch.

  | Command | Fields | Refusals |
  | --- | --- | --- |
  | `borrowBank` | `years` (1/3/5), `amount` | closed or above the limit: `operationUnavailable` |
  | `depositBank` | `years`, `amount` | closed or above cash: `operationUnavailable` |
  | `repayBank` | `loans` (ordered, unique), `amount` | closed, above the selection's amountToday or ECON-F003: `operationUnavailable`; a loan that no longer exists: `staleRevision` |
  | `cancelDeposit` | `deposits`, `mode` (`now`/`atMaturity`), `expectedAmount` | the payout changed or a deposit no longer exists: `staleRevision`; closed or nothing to mark: `operationUnavailable` |

  A refusal books, changes and draws nothing. A wrong subject or id, an unoffered term
  or an empty or duplicate selection is `invalidInput`.

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
cd web && deno task check && deno task test
python3 -m unittest discover -s scripts/tests
python3 scripts/economy-bank-decisions.py --check
python3 scripts/economy-fixtures.py --check [--source-root <archive>]
python3 scripts/review-economy.py --check [--source-root <archive>]
```

`BankCounterTests` drives production code:

- all 25 `bankTerms` cases (rates, interest, amounts due, the counter's 100 × rate
  labels), all 20 `bankHours` cases (status, the corrected admission and next opening)
  and the bundled `bankSettings` case;
- all 11 bank traces against the decided record. Counter operations clamp as the
  source form does and then run `BankCounter`; timers run in the detached economy
  minute. Each step checks bookings (Others, one world revision), cash, both totals,
  the limit, ECON-D005 liabilities, principals, clamps, renewals and the ECON-D016
  warning notice. It also checks that no closed instrument is retained and that the
  queue holds exactly the economy's callbacks;
- that the decided traces differ from P8-02 only in the owner-question cases;
- SCN-027 (rates, interest, −100,000/+100,250 deposit and +1,000,000/−1,049,999 loan
  cash deltas) and SCN-028 (ExAV 105,000/105,000 against the port's 105,000/100,250);
- a Friday loan and a deposit marked to cancel at maturity, which mature on Saturday
  in FIFO order while the counter is closed, and a three-year deposit that renews
  across fiscal and calendar years without a booking;
- the refusals: 08:59, 17:00, 17:59 and the weekend, the limit, cash, overpayment,
  stale instruments, duplicate selections, repeated marking and ECON-F003, each
  atomic;
- session authority in a world without economy state: the quote, Observer refusal,
  invalid shapes, a second Operator's borrow made stale by the first, the source
  totals, the cancellation-payout revalidation, a multi-loan repayment that removes
  the repaid loan's callbacks, and an exact Save 13 reopen. It also covers a closed
  counter that quotes Monday 09:00 and refuses transactions.

## Handoff to P8-12

- The counter panel reads the `bank` quote: status and next opening, the limit, rates,
  and the instrument values for the repay and cancel selections. It clamps with the
  source messages (`BankCounter.Clamp` semantics) and sends the clamped amount.
- The bankbook can list loans and deposits from the published `economy.bank` together
  with the quote's `amountToday`/`amountDue`. A fenced read-only list query, like
  `/api/economy/subsidiary-market`, remains an option.
- The ECON-D016 warning is already a published `EconomyNotice` (P8-05). P8-12 shows
  it as a non-blocking shared notification.
