# P8-08 shared bankruptcy settings and notification — 4 December 2026

**Delivered at bundled browser/portable scope.** P8-08 ports ExAV's bankruptcy
options (the ConfigDialog 破産 tab) and the message that `AccountManager.transact`
shows when it tops up funds. The rescue loop itself was already delivered in the
ledger (`ConstructionAccounts`, P4–P8-05). This slice adds three things:
- the shared increment as an Owner-only world rule;
- the show-message flag as a per-browser preference (removed 8 December, below);
- one non-blocking notification per rescued booking.

Inputs: the [P8-01 contract](web-parity-economy-contract.md) (operation `bankruptcy`;
ECON-D006, ECON-D031, ECON-D033), the [P8-02 fixtures](web-parity-economy-fixtures.md)
(`ledger`, `bankruptcySettings`) and the deferral recorded by
[P8-05](web-parity-economy-transport.md).

## Source behavior

```csharp
// core/world/accounting/AccountManager.cs (883cf7d/trunk)
_liquidAssets -= delta;
while( _liquidAssets < 0 ) {
    if( Core.options.bunkruptMessageFlag )
        MessageBox.Show( MainWindow.mainWindow, "破産しました。お金を増やして続行します" );
    _liquidAssets += Core.options.liquidPlusAtBunkrupt;
}
```

The defaults in `GlobalOptions` are a message flag of true and an increment of
10,000,000,000. The 破産 tab has three parts:
- 破産時にメッセージを表示する (the message flag);
- 破産時に自動復活する資金額 (the increment);
- three radios: 10,000,000,000, 100,000,000,000 and 1,000,000,000,000.

The first radio is pre-checked by the designer. OK writes the checked radio, so a
stored value outside the three offers is saved back as 10,000,000,000 (P8-02
`bankruptcy-other`). Both options live in the machine's options file, not in the
world.

## Contract: Protocol 16, Save 13 unchanged

| Contract | Change |
| --- | --- |
| Save | None. Save 13 already stores `accounts.bankruptcyIncrement` and every entry's `topUps`/`cashAfter`. Pinned save hashes are unchanged. |
| Protocol | **16**. The new `configureBankruptcy` command (`expectedIncrement`, `increment`). `liveMixed` gains the required `bankruptcyIncrement` and `rescues` (at most 16 `AccountRescue` rows). `mixedPatch` gains a required `bankruptcyIncrement` and an optional `rescues`, which replaces the list when present. Generated TypeScript is regenerated. Protocol 15 clients receive HTTP 426. |

This changes the live projection, so it is a protocol revision rather than an
additive endpoint. Peers must see an Owner change without a booking, and the live
projection carries no journal. It is the only way to publish the shared value
and each client's rescue receipts.

## Ledger: each rescue keeps its own increment

`ConstructionAccounts.Restore` and the client's `validMixedAccounts` used to replay
every retained entry with the one current increment. After a change, an earlier
rescue would therefore be refused, or recomputed with the wrong amount.

Recording the increment per entry would need a Save 14 and 8 more bytes per entry.
Instead, the increment is **derived from the entry**. It equals the funds added
(`cashAfter` minus the remainder `cashBefore − expenditure + revenue`) divided by
`topUps`. The entry is admitted only when all of these hold:

- the division is exact;
- the increment is the current setting or one of the three offers;
- `0 ≤ cashAfter < increment`.

The last condition is the source loop's minimal count. An entry with `topUps = 0`
needs a nonnegative remainder equal to `cashAfter`. This is
`ConstructionAccounts.RescueIncrement`, and `mixed-state.ts` checks the same rule.

Consequence: a rescue by any offered increment is a legal history. The same
remainder rescued once by 10^11 is admitted even if the world never used 10^11.
An unoffered, non-current increment (e.g. 5×10^9 from a doubled `topUps`) and a
non-minimal loop are refused. Compaction is unaffected, because folded entries
keep their cash and rescue totals in the baseline.

`ConstructionAccounts.WithSettings` returns the same journal, cash, totals and
history with the new increment. Only later bookings use it.
`MixedSessionState.WithEconomicSettings` carries the world, clock, queue and
random streams over unchanged and advances only the **session** revision. The
world (geometry) revision does not change, so nothing is rescheduled. The client
exempts `bankruptcyIncrement` from its "changed mixed member needs a geometry
revision" check, as it does for `queue`.

## Authority (ECON-D006, ECON-D031)

`configureBankruptcy` joins the command FIFO and is checked at execution:

| Condition | Result |
| --- | --- |
| Operator or Observer | `notAuthorized` (shared rules are Owner-only, as for development settings and saves) |
| `increment` not one of the three offers (P8-02 `bankruptcy-other`, `bankruptcy-zero`) | `invalidInput`; nothing changes |
| `expectedIncrement` differs from the current value | `staleRevision` |
| The current value again | Accepted no-op: no revision and no publication |
| A terrain world | It gets default accounts first and becomes a railway world, as with the development settings and colour test |
| The prototype reference world | `operationUnavailable` |
| The current value is not an offer and a retained rescue used it (constructible only in tests or forged state) | `invalidInput`: the successor would not reopen, so the transition check refuses it atomically |

The socket shape check (`NetworkEndpoints.Valid`) admits positive amounts only.
Clock ticks do not stale a draft; only a change of the increment does.

## Notification

**Receipts.** `liveMixed.rescues` lists the newest 16 retained journal entries
that needed rescues, oldest first. Each row has the entry's sequence, minute,
operation, genre, `topUps`, its own increment and `cashAfter`
(`MixedWire.Rescues`, cached per accounts value). The list is a pure function of
the saved journal. Reopen therefore republishes the same receipts, and a patch
carries the list only when it changes. The client checks the bound and the order,
that each sequence is at most the cursor, that each minute is at most the clock,
and each row's offered-or-current increment and minimal `cashAfter`.

**Which receipts notify.** Receipts already present when a browser first sees a
world (join, reload or a new epoch) are history and are never announced. After
that, each receipt with a higher sequence is announced once, oldest first. This
includes receipts that a resynchronizing snapshot still lists after a reconnect.
Rescues caused by any participant's command or by a scheduled minute reach every
peer.

**Presentation.** The source showed one modal per loop iteration. The port shows
**one non-blocking notice per rescued booking** (ECON-D006), worded as the source
message followed by its details:

- EN: "Bankrupt. Funds were increased to continue: {count} × {increment} ({total})
  for a {genre} payment. Funds are now {cash}."
- JA: 「破産しました。お金を増やして続行します（{genre}の支払い：{increment} ×
  {count}回 = {total}、資金 {cash}）。」

Notices sit in a polite live region above open panels. Each has a Dismiss (×)
button, the latest four are kept, and dismissal is local. On narrow screens the
notices sit under the tool strip, because the bottom-sheet panel covers the
lower map. They never pause shared time.

## Browser workflow

**Settings ▸ Bankruptcy (破産)**, after the game-message settings.

- **Funds added automatically on bankruptcy** (破産時に自動復活する資金額). Three
  radios showing ¥10,000,000,000, ¥100,000,000,000 and ¥1,000,000,000,000. The
  radios are disabled for Operators and Observers, with an owner-only note.
  - The Owner's choice applies at once, against the amount shown. There is no
    Apply or Cancel and no draft. While the command is pending the radios are
    disabled; if it is refused (for example, stale because the rule changed
    elsewhere), the current amount shows again and the reason is in the messages.

**Owner revision, 8 December 2026.** The show-message check box
(破産時にメッセージを表示する, `freetrain-online.bankruptcy.message.v1`) was removed:
every rescue shows its notice and always enters the news ticker. Its help text and
the increment's help text were removed, so the manual (P9-HELP) explains the rule
instead. Apply/Cancel and the shell-kept draft were removed too, as above.

## Verification

| Check | Result |
| --- | --- |
| `BankruptcyTests` (8) | **P8-02 settings (6 cases).** Defaults; the three offers accepted; 5×10^10 and 0 refused with byte-identical saves. **Authority.** Operator/Observer `notAuthorized`, stale `staleRevision`, no-op without a revision. A change keeps the journal, cash, clock, queue, random streams and world revision; its delta carries only the increment; it reopens exactly. **Forced deficit at each increment.** Funds of 5,000,000 and a 10,000,000 stadium reinforce through the session give one top-up and `cashAfter = increment − 5,000,000`. The live receipt and delta are checked, top-ups are excluded from sales, and the next spend has no rescue. **Mixed history.** A 10^11 rescue, a 10^10 setting and a session 10^12 rescue reopen with exact bytes, cash, totals and per-entry increments under the 10^10 setting, through both the codec and `LoadSave`. A forged unoffered rescue is refused. **P8-02 ledger (7 cases).** Each case is reached by an Owner change from another value, and restore under a third setting reproduces every step and notification. Also covered: a change that would strand an unoffered rescue is refused atomically, the terrain world becomes a railway world, the reference world is unavailable, and the receipt list is bounded to the newest 16. |
| Updated .NET tests | `RailwayBookingTests` now expects a restore under a different current setting to succeed, and a doubled `topUps` (an unoffered increment) to be refused. Protocol version assertions moved to 16. The economy publication fixtures (`economy-v13.json.{before,snapshot,delta}.json`) were regenerated with `FREETRAIN_ECONOMY_OUTPUT`. The save bytes are identical. |
| Web unit (`bankruptcy.test.ts`, 8) | P8-02 settings offers and defaults. The preference default, `off` value and storage failures. Live validation and its refusals: missing members, an unoffered increment, a non-minimal rescue, a row beyond the cursor or the clock, bad order, more than 16 rows. A non-offered current setting is admitted. A patch replaces the increment and receipts. A settings-only delta needs no geometry revision. Tracker semantics. EN/JA notice text. Durable journals: a mixed history is admitted, a non-minimal or unoffered rescue is refused, and live-only members are refused. `contracts.test.mjs` covers the command fixture. `city-state.test.ts` builds its hand-made live projection with the new members. |
| Chromium (`bankruptcy.spec.ts`) | The P8-05 economy fixture with funds replayed down to 5,000,000. EN desktop Owner, EN Operator and JA narrow touch Observer. Source defaults; disabled radios and the owner-only note for non-Owners. Operator and unoffered commands are refused. The Owner applies 10^11 and all peers follow. A stale draft is disabled until Cancel; a draft survives closing Settings. An Operator reinforce books exactly one 10^11 top-up. Every peer gets one notice: the EN text is exact, the JA source message is present, and a hit test shows the narrow notice is above the open sheet. Dismissal is local and the next spend gives no second notice. With the Observer's message off, a replaced world at 10^12 notifies the Owner and Operator only. Restart reopens the accounts exactly with no re-announcement, and each browser keeps its preference. EN/JA screenshots. |

| Full runs | .NET **2,820/2,823**. The 3 failures are the load-sensitive `HeightmapTests` allocation envelope that P8-06 recorded; it passes alone with `BankruptcyTests` (34/34). Web unit **524 + 2**, `deno task check` 0 errors. Full Chromium **429/435**. The 6 failures (bridge, girder and slope duplicate-receipt wires, two object-removal track checks, one railway-rendering pixel check) fail identically, at the same assertions, on an unmodified `fa4641d7` worktree, so they predate P8-08. The P8-01 review and P8-02 fixtures pass offline and against the archive. Python 311 run, 1 existing skip. Project boundaries and `git diff --check` pass. |

No save version, limit, native/optional or P8-exit credit. The P8-12 bank warning
notice is separate (ECON-D016) and still unpresented.

## Hard bankruptcy (26 December 2026)

Owner request; not in ExAV, which always adds funds. **Continue game after bankruptcy**
(破産後もゲームを続ける) comes first in the Bankruptcy section and is checked by default.
Only the Owner can change it, and a change applies at once. Cleared, the game ends when
funds run out, so the three amounts are disabled.

- **When.** Funds reach zero, or a payment exceeds them, whether a player's command or a
  scheduled minute books it. Spending exactly everything counts, for example a deposit of
  all funds.
- **Ledger.** `ConstructionAccounts.Transact` adds nothing: funds become zero and stay
  zero, so later calls of the same operation or minute cannot revive the company. Every
  call is still booked in full, which keeps the account summary exact. No rescue receipt
  exists, so no rescue notice appears.
- **Game over** is `IsGameOver`: the rule is on and funds are zero. It needs no field of
  its own, and a save of such a world is over when it is loaded. The rule cannot be turned
  on at zero funds, where it would end the game at once.
- **Session.** The clock pauses in the same minute, and every command is rejected with
  `gameOver`. Loading a save, importing one and creating a world still work.
- **Checkpoint.** The automatic and shutdown checkpoints skip a world that is over, so the
  last one from before the bankruptcy can still be loaded. A server restart therefore
  resumes from that checkpoint. Saving by hand still works.
- **Dialog.** Every participant sees **Game Over**. **Load game** opens *Open and save*
  and **New world** opens the New world panel; both are for the Owner only. Closing either
  panel without replacing the world brings the dialog back. A new world starts with the
  rule off, like any other. **Leave game** is for everyone;
  other participants are told to leave and join another game.
  Escape does nothing. Unsaved drafts are discarded.

Tests: `HardBankruptcyTests`, `bankruptcy.test.ts`, and the second test of
`bankruptcy.spec.ts`. The wire fields are in the
[protocol notes](../protocol/README.md#hard-bankruptcy-additive).
