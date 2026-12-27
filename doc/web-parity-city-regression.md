# P7-30 city cross-tool, multiplayer and rollback regression

P7-30 adds integrated regressions on the P7-29 mixed city. No production code
changed. The authority remains stable ExAV
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, and there is no save, protocol,
content or locale change. The domain cases are
`tests/FreeTrain.Online.Tests/MixedCityRegressionTests.cs`; the browser
journey is `web/tests/browser/city-multiplayer.spec.ts`.

Every scene is a real minute of the [P7-29 seeded trace](web-parity-mixed-city.md):
minute 13,199 (one minute before the development build), 13,200 (the
automated 2×2 site at (39,18)) and the run to its completion at 13,857.
Nothing is seeded by hand except where a case names its injected fault.
The minutes below are those of the first delivery; the trace's current site and
completion minutes (14,640 and 16,532) are in the P7-29 document.

## Shared growth and open quotes

At 13,199 an Owner quotes five tools on the cells the computer is about to
build: a corner raise, a road, a land purchase, the same fixed building and a
station. All are legal. A peer Operator then steps once, and the hourly
development step starts the site; the saved world equals the P7-29 site save.

- Each footprint quote, committed afterwards, is rejected `staleRevision` and
  leaves the save unchanged.
- Renewed quotes reject with each tool's own predicate: terrain `occupied`,
  road `obstacle`, land `noEligibleCells`, building `invalidPlacement`,
  station `obstacle`.
- The Owner's settings draft compares values only, so the unrelated growth
  keeps it valid. Applying it changes `replacementFactor` and leaves the
  callback queue, plans and random streams exactly as they were. A second
  draft based on the replaced values is `staleRevision`.
- A land quote for a disjoint 2×2 parcel beside the site is still valid after
  the step and the site, as the P7-15 relevance rule requires. It charges its
  quoted amount once; the same command again is `staleRevision`.
- The site's construction cells and callbacks are unchanged by these edits.

## Roles, receipts and identities

Four peers join one `NetworkSession` on the site save: an Owner, two
Operators and an Observer.

- The Observer's cancel, step, building and settings commands are
  `notAuthorized`. An Operator's settings command is `notAuthorized`.
- Both Operators cancel the automated site in the same boundary. FIFO accepts
  the first; the second is `staleRevision`. The delta removes the site's
  entity ID, its construction callbacks leave the queue, cash is unchanged
  and the development plans are untouched. Two snapshots at the same revision
  serialize identically.
- The first Operator disconnects before reading its acknowledgement and
  reconnects. Retrying the identical receipt returns the original acceptance;
  the same request ID with another payload is `requestConflict`.
- Rebuilding the same building on the same cells creates a new identity,
  charged once. The old site's cancel under a new request, and the rebuild
  repeated, are `staleRevision`.
- An Owner world replacement fences the earlier receipt and the old query
  (`staleEpoch`). Sixty minutes from the replaced world equal sixty minutes
  from an untouched reopen.

## Injected late failures

Each fault runs the faulty session in lockstep with a clean one. Callback
faults are transparent until the first affected minute (identical bytes every
minute before it). The fault must fail exactly at the minute where the clean
run first performs the affected work, and nowhere else.

| Fault | Injection | Fails at | Exception |
| --- | --- | --- | --- |
| city-effect | A real train callback's land-value and unload effects, followed by one invalid (NaN) land-value effect | 13,224 | `ArgumentException` |
| booking | Opening cash chosen so the first real unload revenue exceeds Int64 by one | 13,264 | `OverflowException` |
| development | The production development step draws, fits and builds, then the callback fails | 13,200 | `OverflowException` |
| station | Production station statistics, then the station callback fails | 13,200 | `OverflowException` |
| queue | Scheduler order counter at Int64.MaxValue | 13,200 | `OverflowException` |
| completion | Completion valuation of the automated owner fails after its listener attaches | 13,857 | `OverflowException` |
| allocator | Entity allocator at Int64.MaxValue: no identity for the completed owner | 13,857 | `OverflowException` |

At the failing minute the published world object, the canonical save bytes,
the clock and the previous minute's transient effects are unchanged; a second
attempt fails the same way. For callback faults, the same saved minute
reopened without the fault continues exactly like the clean run. Through
`SessionHost`, Step is rejected `operationUnavailable` with reason
`minuteRejected` and changes nothing; Run halts without advancing, with
`haltReason` `minuteRejected`, and only the session revision moves. For the
completion and allocator faults, cancelling the failing site is still
accepted and time then continues.

## Browser journey

`city-multiplayer.spec.ts` loads the P7-29 `mixedCity` fixture (minute
13,199). An EN desktop Owner and a JA 430×860 touch peer:

1. The Owner opens Development settings and edits `replacementFactor`. The JA
   Operator steps once; both browsers converge exactly to the P7-29 site
   state. The Owner's draft, Apply button, camera and canvas instance are
   unchanged.
2. The Owner applies by Return and the acknowledgement is lost after server
   acceptance. The browser shows the unresolved-outcome message, reconnects
   and never resends. The setting is applied once; queue and plans are
   unchanged. The disconnect gate closed the panel, but the shell kept the
   draft: reopened, it is marked stale and Apply is disabled until the Owner
   reviews it. The identical receipt returns the original acceptance; a new
   request ID with the old expected values is `staleRevision`.
3. The JA Operator sees the live values read-only; its direct settings
   command is `notAuthorized`.
4. The peer rejoins as an Observer. The cold join converges exactly, its
   step and site-cancel commands are `notAuthorized` and save download is
   HTTP 403.
5. The Owner starts a new draft and replaces the world with the baseline save.
   The replacement closes the panel and discards the draft: reopened, all
   eleven fields show exactly the text shown for the baseline world, Apply is
   disabled and nothing is stale. The canvas instance survives and the old
   command is `staleEpoch`.

## Verification

Fresh runs on 1 December 2026: all **2,667 .NET** tests pass (9 new), with
no skips. **495 Deno** tests, `deno task check` (generated contracts, content,
EN/JA locales, browser source policy, Svelte with zero errors or warnings),
project boundaries and `git diff --check` pass. Only the new critical
Chromium spec ran, by owner request. It failed three times on test-side
issues before passing: the panel closes on disconnect and on replacement, and
a direct command must carry exactly the eleven setting fields. It then passed
twice in a row.

Nine rule mutations were applied one at a time to production code:

| Mutation | Result |
| --- | --- |
| No receipt deduplication | Caught (roles/receipts) |
| Settings ignore expected values | Caught (shared growth) |
| Operators may apply settings | Caught (roles/receipts) |
| A failing minute publishes its partial successor | Caught (3 faults) |
| Land quotes fenced by any geometry change | Caught (shared growth) |
| Network layer skips the epoch fence | Caught (roles/receipts) |
| Minute failures report `clockLimit` | Caught (all 7 faults) |
| Passenger feedback accepts non-finite amounts | Survived: `CityHeat.Deposit` rejects the same value |
| City quotes skip the session-revision fence | Survived: the cancelled owner is missing, which is also `staleRevision` |

Reproduce:

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release -m:1 -p:UseSharedCompilation=false --filter 'FullyQualifiedName~MixedCityRegressionTests'
deno task --cwd web build
deno task --cwd web test:browser:run city-multiplayer.spec.ts --project=canonical --workers=1
```

## Limits

- One seed, one city and the delivered tools; no new failure class is added
  to production code.
- Faults are injected through the existing trusted dispatcher seams and
  through state the save format can carry; a real out-of-memory or process
  crash is P7-31's recovery work.
- Recovery, checkpoint and restart continuation remain P7-31; capacity P7-32.
