# P7-31 city save/reopen, checkpoint and recovery continuation

P7-31 verifies that the P7-29 mixed city continues exactly across reopen, disk
checkpoints, backup slots, graceful shutdown, a killed server and independent
restore. No production code changed. The authority remains stable ExAV
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`. There is no save, protocol,
content or locale change: the current format stays Save11/protocol13. The domain
and server cases are in
`tests/FreeTrain.Online.Tests/MixedCityContinuationTests.cs`; the browser
journey is `web/tests/browser/city-continuation.spec.ts`.

Every scene is a real minute of the [P7-29 seeded trace](web-parity-mixed-city.md)
(seed 3, `landPriceScale` 2.5). Nothing is reconstructed or seeded by hand.
The minutes below are those of the first delivery; the trace's current site and
completion minutes (14,640 and 16,532) are in the P7-29 document.
Current-format continuation grants no P10 historical-import credit.

## What is compared

At each comparison the test checks these named parts first, so a failure names
what diverged. It then compares the whole canonical save byte for byte:

- accounts (cash and the ordered journal)
- entity ownership and revisions
- both listener directions: provider → stations and station → providers
- producers
- heat `q`, `back` and `rho` buffers
- settings, search plans and the land-value cache
- random streams and the entity allocator
- the callback queue, including its order counter

`q`, `back` and `rho` are saved directly, so no reconstruction is reviewed or
needed. After each reopen an invariant check requires:

- exactly one registration per train, station hour/day timer, heat timer,
  development timer, construction voxel and subsidiary
- no duplicate handler IDs or orders
- reciprocal listener edges in both directions
- a listener for every producer
- the last journal entry's balance equal to cash

## Every boundary class, through February

The test runs the city from its construction (minute 480, 1 January 08:00) to
minute 44,641 (1 February 00:01). It classifies every minute by what that
minute executes. For each of 30 classes, it cuts at the first occurrence: one
minute before, at it and after it. Each cut writes a checkpoint through one
`SaveStorage` lifetime and reads it through another. The bytes must round-trip
exactly. The reopened branch then runs beside the uninterrupted one past the
next hour, compared every minute for three minutes and again at the end.

| Class | First minute |
| --- | --- |
| Passenger land-value deposit | 482 |
| Construction callback | 527 |
| Unload revenue | 538 |
| Station hour; hour; development, station and train due together | 540 |
| Construction and train due together | 540 |
| Passenger transport | 768 |
| Heat diffusion; heat, station and train due together | 1,080 |
| Station day; midnight; weekday/weekend change | 1,440 |
| Catalog completion; provider attach | 2,302 |
| Holiday ends (4 January) | 4,320 |
| Vacation ends (6 January) | 7,200 |
| Weekly rotation; search plans created | 8,640 |
| Search `Start` | 8,700 |
| Search `SelectStruct1` | 8,760 |
| Search `SelectStruct2` | 8,820 |
| Search `End` | 8,880 |
| Search `FitPlace`; development site | 13,200 |
| Development completion | 13,857 |
| Subsidiary repricing; `subsidiaries` draw; listing (P8-09) | 23,803 |
| Month (February) | 44,640 |

**P8-09 rebase (4 December).** Three classes were added for the subsidiary market:
repricing, a `subsidiaries` draw and a listing change. All three first occur at
minute 23,803, when the half building is repriced, draws 0 and is listed (ECON-D009).
Prices are assigned (ECON-D010). See the [subsidiary market](web-parity-economy-subsidiaries.md).

Result: 67 branches over 3,460 branch minutes (62 over 3,368 before P8-09). Separately, a twin of the
whole run is reopened from disk at every cut, and in memory at every minute
from 13,199 to 13,858 (656 reopens). It runs to 15,297 and equals the
uninterrupted run at every cut and at its end. The uninterrupted run then
continues alone to February; the city keeps growing on the way (14 development
sites and 13 provider attaches in total). The run's final state passes the
invariant check.

`Build` is never a saved phase in production: FitPlace builds in the same call
and hands the site over. A saved `Build` plan resumes through FitPlace; that
path is covered by the P7-26 domain tests, not this trace.

## Edits with cancelled and replaced timers

Starting from the completion save (13,857), each edit is sent both to the live
host and to a host reopened from a disk checkpoint. Both successors must be
identical. Then the edited state is checkpointed again, and both run on
(usually 61 minutes) and must still be identical:

1. Demolish the developed producer. Its producer, both listener directions
   and its demand go together.
2. Rebuild it from the catalog. This registers one construction callback per
   voxel.
3. Cancel that rebuild. Its callbacks leave the queue.
4. Rebuild again. The new site gets a new identity and later orders.
5. One minute before it completes, checkpoint; the completing minute is the
   edit. It attaches a new provider listening to the east station.
6. Remove the east station. Both station timers, its listener edges and its
   platform hosts go.
7. Rebuild the station at the same place. It gets a new identity and two new
   timers.
8. Rehost both platforms on the new station.
9. Buy a 3×3 parcel, then sell it.
10. Lay a 13-cell road.
11. Change the diffusion cadence to 5 hours. The registered heat timer is
    kept, as the source requires, and 601 minutes then continue exactly.

## Server backup, shutdown, crash and restore

These cases use the real server pipeline in process: the HTTP save endpoints,
the WebSocket step command, `SessionDriver` shutdown and the startup
checkpoint restore.

- The city at 13,199 starts from `checkpoint.json` and downloads exactly.
- The Owner's backup to `slot1` is byte-identical.
- One step over the socket gives exactly the build minute.
- Graceful shutdown writes the final checkpoint: exactly the build minute.
- A half-written `.save-*.tmp`, as left by a crash during a later write, does
  not affect restart. The last complete checkpoint is restored, with no
  startup error.
- Sixty more steps equal the independent uninterrupted oracle (13,260).
- Loading the backup restores 13,199 exactly, and its build minute replays
  exactly.
- After an explicit checkpoint and a third restart, the city again runs 60
  minutes to the oracle. The backup file is unchanged throughout.

### Rejected inputs

Eight kinds of invalid input are tested:

| Kind | Rejected as |
| --- | --- |
| Corrupt (truncated) | `invalidSave` |
| Missing pack hash | `incompatibleSave` |
| Unknown city structure recipe | `invalidSave` |
| Producer naming a missing owner | `invalidSave` |
| Listener naming a missing provider | `invalidSave` |
| Heat buffer size | `invalidSave` |
| Heat timer mismatched with the queue | `invalidSave` |
| 256 MiB + 1 (sparse file) | `saveTooLarge` |

For each kind, the bad file is installed as both the checkpoint and `slot3`,
with the valid backup in `slot1`. Startup reports the code, discards only the
checkpoint and keeps both named slots. Loading the backup and stepping gives
the build minute exactly. Then:

- the same bad input uploaded (except the oversized one) is rejected with the
  same code
- loading `slot3` is rejected with the same code

Neither changes the world or the file. An explicit checkpoint and a restart
then restore the city exactly, with both slot files intact.

## Browser journey

`city-continuation.spec.ts` uses the new `cityContinuation` fixtures. They are
13,199, 13,200 and the uninterrupted 13,260, produced by
`City_continuation_browser_fixtures_are_uninterrupted_trace_successors`. The
participants are an EN desktop Owner and a JA 430×860 touch Observer:

1. **Load:** the Owner loads 13,199. Both browsers equal the fixture's live
   state, and the download is its exact bytes.
2. **Backup:** the Owner backs up to `slot2` through the Saves panel; the
   downloaded file is byte-identical.
3. **Rejected uploads:** truncated, missing-pack, broken-producer,
   mismatched-heat-timer and 256 MiB + 1 uploads each show their EN message.
   No replacement dialog appears, and the epoch and world are unchanged.
4. **Graceful restart:** the Owner steps the build minute. The backend is
   stopped with SIGTERM and restarted. Both browsers reconnect to exactly the
   build minute.
5. **Crash:** the Owner steps once and writes an explicit checkpoint
   (13,201), then steps two more minutes. The backend is killed with SIGKILL,
   so no shutdown checkpoint runs, and restarted. The restored minute must lie
   between the explicit checkpoint and the killed minute; in the recorded run
   it was 13,201. Stepping on to 13,260 gives exactly the uninterrupted
   oracle's bytes, and both browsers hold its live state. The process log
   records the backend's exit signal as `SIGKILL`.
6. **Restore:** loading the `slot2` backup restores 13,199 exactly, and the
   build minute replays exactly.

To support step 5, the managed browser fixture gained a `crash` action and
`restartCheckpoint` gained a crash option. The graceful restart is unchanged.

## Verification

Fresh runs on 1 December 2026:

- **.NET:** 2,679 tests (12 new) with no skips; 2,678 passed. The heightmap
  allocation-envelope case (32×32×64) failed under full parallel load and
  passed alone, as recorded in P7-28/29.
- **Deno:** all 495 tests passed.
- **`deno task check`** passed: generated contracts, content, EN/JA locales,
  browser test policy, and Svelte with 0 errors and 0 warnings.
- Project boundaries and `git diff --check` passed.

Only the new critical Chromium spec ran, by owner request. Its first run
failed on a test-side issue: a direct step command does not satisfy the
UI-action helper. It then passed twice in a row. Recorded evidence:
`city-continuation-ja-recovered.png` shows the JA Observer reconnected after
the crash, though the camera sits at the map edge; the exact state assertions
are the witness. `city-continuation-en-restored.png` shows the restored
backup.

Six rule mutations were applied to production code one at a time, and all
were caught:

| Mutation | Result |
| --- | --- |
| Heat `back` restored from `q` | Caught, first by the shared P7-29 trace's reopen check |
| Plan strength restored as float32 | Caught, first by the shared P7-29 trace |
| Land-value cache dropped on read | Caught, first by the shared P7-29 trace |
| Rejected checkpoint kept at startup | Caught by all 8 rejection cases |
| No shutdown checkpoint | Caught by the backup/shutdown case |
| Named slot written to the checkpoint path | Caught by the backup/shutdown case |

The first three trip the P7-29 trace's own reopen assertions, which the P7-31
cases depend on, before any P7-31 assertion runs.

Reproduce:

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release -m:1 -p:UseSharedCompilation=false --filter 'FullyQualifiedName~MixedCityContinuationTests'
deno task --cwd web build
deno task --cwd web test:browser:run city-continuation.spec.ts --project=canonical --workers=1
```

## Limits

- One seed, one city and the accepted settings.
- The year boundary (minute 525,600) is not run; the month boundary is.
- The in-process server tests cover graceful shutdown and a simulated
  interrupted write. The real process kill is the browser journey's.
- A crash during a write leaves its `.save-*.tmp` behind: startup ignores it
  but never removes it. This is recorded, not changed.
- The Linux container and other browser engines were not run.
- Capacity and measured resources remain P7-32.
