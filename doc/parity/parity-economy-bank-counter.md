# P8-12 bank counter and bankbook browser workflows

P8-12 ships ExAV's bank windows as two browser panels: **Game ▸ Bank counter**
(`BankCounterForm`, 銀行窓口) and **Game ▸ Loans and deposits** (`BankbookWindow`,
負債と預金, menu 借入金・預金一覧). It builds on the
[P8-11 bank domain](parity-economy-bank.md): the rate functions, the loan limit,
the counter's hours, the `bank` quote and the four transaction commands. The authority
is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`plugins/jp.co.tripod.chiname.financial.bank/` (`BankCouterForm.cs`,
`BankbookWindow.cs`, `BankbookListHelper.cs`, `DebtEx.cs`, `plugin.xml`).

The wire stays **protocol 16** and saves stay **Save 13**. P8-12 adds no endpoint,
command or wire field. The panels read the published `economy.bank`, and transactions
use the P8-11 `bank` quote and commands.

## Counter (BankCounterForm)

Since 27 December 2026 (owner direction) the counter follows the source window's layout in the
port's own style. Total funds and total debt are at the top left, the bank's status and next
opening beside them, and the bank's logo at the top right (`pictureBox1`; moved here from the
View menu). Each page has its form above its list, and the four tabs run along the bottom. The
window is 880 px wide so every list column fits in English and Japanese. A review takes the
list's place until it is confirmed or cancelled. On a phone the form stacks, the list scrolls
sideways and the tabs stay at the lower edge of the panel.

| Source | Browser |
| --- | --- |
| `ShowBankCounter`: when closed, 営業開始までお待ちください and the window opens by itself at the opening time | The panel opens at any time. It shows the status (営業/閉店/休日) and, when closed, the next opening (ECON-D014) with the time left, for example “Fri 09:00 (in 16 h 0 min)”. While the counter is closed every transaction button is disabled and the source message is shown. Nothing opens by itself. |
| Header 資金総額 (`liquidAssets`) and 負債総額 (`totalDebts`) | Total funds (cash) and total debt (the bank's running `totalDebt`, ECON-D005). They update live. |
| `tab_main`: 借入, 返済, 定期預金, 定期解約 (tabs at the bottom; 借入 selected, focus in its amount box) | A tab list along the bottom, in the same order, with Borrow selected. Arrow keys, Home and End move between tabs. A pointer selection moves focus to that tab's amount box. |
| 借入: 期限 radios １年/３年/５年 with 借入利率 labels (`100 × GetDebtInterest`), 限度額, 借入額 + MAX, 決定, `list_loan` | Term radios with the rate labels (5%, 6%, 7%), the borrowing limit (ECON-D012), the amount box with MAX (fills the limit) and **Borrow**, then the loan list. |
| 返済: `list_repay` (multi-select), 返済額 + MAX (Σ amountToday of the selection), 決定 | The loan list with a check box per row, the amount box with MAX and **Repay**. |
| 定期預金: 満期 radios with 預金利率 labels, 預入額, 対資金 95%/75%/50%/25% (`liquidAssets × p / 100`), 決定, `list_deposit` | Term radios with the rate labels (0.25%, 0.75%, 1.25%), the amount box, the four fills and **Deposit**, then the deposit list. |
| 定期解約: `list_cancel` (multi-select), 現在利息 and 満期日利息 of the selection, 即日解約 and 満期日解約 | The deposit list with check boxes, the selection's current interest and interest at maturity, **Cancel now** and **Cancel at maturity**. |
| 決定 and the cancel buttons act at once; clamps show 限度額一杯まで借り入れます, 全資金を預金します and 返済額以上の額は支払われません; an empty selection shows 対象リスト行を選択してください; v ≤ 0 does nothing | Each button first reviews the server's `bank` quote (ECON-D031) and clamps against it: the limit for a loan, current cash for a deposit, the selection's `amountToday` for a repayment. A clamp shows the source message in the review. The review shows the term, rate, interest at maturity, amount due and maturity date (borrow and deposit); the per-loan allocation in list order, full or partial (repay); the payout (cancel now); or that the deposits will not renew (at maturity). Only **Confirm** sends `borrowBank`, `depositBank`, `repayBank` or `cancelDeposit` with the clamped amount, the selection in list order and, for cancel now, the expected payout. An empty selection shows the source message. An amount of zero or less does nothing, with a hint. |
| Amount boxes accept digits only (`numelicEdit_KeyPress`) | Digits only, at most Int64. Anything else gets a hint and is not sent. Port addition (STRETCH-STEPPED-INPUT, 29 December 2026): −/+ and the arrow keys step the first digit from ¥1,000,000, and Page Up/Page Down go to the next power of ten, up to the limit, the selected loans' total or the funds (`lib/stepped-input.ts`). |
| Labels say 千円 (designer residue) and `InitializeComponent2` sets 円 | Raw yen amounts (ECON-T002, ECON-D032). |

Term, amounts and selections are local to each browser. Panels never pause shared time.

## Bankbook (BankbookWindow, BankbookListHelper)

| Source | Browser |
| --- | --- |
| Tabs 借入金 and 定期預金 | Loans and Fixed deposits tabs; arrow keys, Home and End. |
| `tl_status` 営業/閉店/休日, following `onBusinesStatusChanging` | The status, and the next opening when closed. |
| `cb_status` 銀行窓口 (opens the counter) | A **Bank counter** button that opens the counter panel. |
| Loan columns ID (hidden), 返済期日, 借入額 (`corpus`), 利率 (`P2`), 満期利息 (`interestDue`), 借入日 | The same columns. The ID is the row's data attribute. |
| Deposit columns ID (hidden), 満期日, 預金額, 利率, 預入日, 備考 (元利継続 or 満期日解約) | The same columns. |
| — | Two added columns, Current amount (`amountToday`) and Amount at maturity (`amountDue`), as the P8-12 scope requires. The totals of debt and deposits are shown above the tabs. |
| Rows are added, updated and removed by asset events | Rows follow the published bank on every peer: a loan, deposit, repayment, cancellation, maturity or renewal elsewhere appears at once. |

The counter's lists use the same columns with selection check boxes in the repay and
cancel tabs. Dates use the source `year/month/day` form.

## Values

`lib/bank-counter.ts` derives every displayed value from the published bank. It mirrors
P8-11 `BankCounter`/`BankTimers` in the same binary64 order and truncation (ECON-D013):
`interestDue = (long)(corpus × rate × years)`, loan `amountToday` (whole terms only, plus
the fixed repaid interest), deposit `amountToday` (whole elapsed years at the minimum
rate), the rate functions, the status and the next opening. The unit tests check it
against all 25 P8-02 `bankTerms` cases, all 20 `bankHours` cases and the server's quote
for the fixture world. The browser never sends a derived value without review. Each
transaction clamps against the fresh quote; the server refuses rather than re-clamps.

## Live updates and stale reviews

The lists and totals change with the published bank, with no request. An open review is
withdrawn and marked stale (“The bank changed since this was reviewed”) when the debt
limit changes (any loan or repayment, as the server's quote fingerprint), when a reviewed
loan or deposit changes or disappears, or when the quote expires. When the counter closes
the review is withdrawn with the wait message. It is withdrawn without a message when the
connection drops or the role becomes read-only. Cancel and Escape book nothing. A refused
confirmation shows `staleRevision`, `operationUnavailable` or the server's code. The server
revalidates independently, so a held quote that the browser would have withdrawn is refused.

## Loan warning

ExAV's `DebtEx.warningBeforeDue` (借入金の返済期限が近づいています。) never shows,
because `canceled` starts true. P8-04 corrected it (ECON-D016). The server's
`EconomyScheduler.Notices` is a loan still outstanding whose warning one-shot ran; it is
not on the wire. Every peer sees the same transition in the published bank (the loan's
`warningCallback` clears while the loan remains). The shell therefore shows one
non-blocking, dismissible notice per loan on every peer, with its due date, in the
notice area the bankruptcy notices use. Dismissal is local. A world seen for the first
time (join, reload, reopen or a new epoch) is history and is not announced, so a restart
does not repeat the warning. The area's accessible name is now the general “Notices”
(お知らせ).

## Roles

Owner and Operator transact. Observers see both panels, the status and the lists, but
every transaction button is disabled with a note, and the server refuses their commands
(`notAuthorized`).

## Not shipped

The column-width arithmetic is native presentation. The source's automatic opening
of the counter at the opening time is replaced by the status and time to opening.

## Verification

```sh
dotnet test FreeTrain.Online.slnx -c Release
cd web && deno task check && deno task test
cd web && deno task build && deno task test:browser:run bank.spec.ts
```

| Test | Covers |
| --- | --- |
| `BankCounterWindowTests` (3) | The fixture world: four instruments opened through production `BankCounter` at open hours (one deposit marked to cancel at maturity), the clock moved with no callback in between, the open quote, loan 2's warning one Step ahead (with the published notice once), closing on the second Step (Friday 09:00 next) with transactions refused, and the committed `bank-v13.json` with its open and closed quotes (`FREETRAIN_BANK_OUTPUT` rewrites them), reopening exactly. |
| `bank-counter.test.ts` (6) | All 20 `bankHours` cases (status and next opening), all 25 `bankTerms` cases (rates, interest, amounts due and the counter labels), the bankbook rows equal to the fixture quotes, digit-only amounts, clamps, fills, the repay allocation, the cancellation payout, review staleness and the warning tracker. |
| `bank.spec.ts` (Chromium) | EN desktop Owner, JA narrow touch Operator and EN Observer: exact bankbook rows on every peer; keyboard tabs; the counter opened from the bankbook; Observer refusals in the UI and on the server; a five-year loan reviewed with its term, rate, interest, due amount and date that makes the Operator's MAX review stale (and a held quote `staleRevision`); the limit clamp and an unclamped `operationUnavailable`; a JA 25% three-year deposit and the all-funds clamp; a two-loan repayment in list order with Escape and Cancel booking nothing and the ECON-D035 totals; cancel now and at maturity; the loan warning on every peer with local dismissal; closing time withdrawing an open review with the next opening on every peer and the server refusing; a checkpoint restart that reopens exactly without repeating the warning. |
