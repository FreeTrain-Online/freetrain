# P8-26 — Economy capacity and resource measurements (partial)

6 December 2026. **Partially delivered; wrapped up early by owner request.** No production
code, save (14), protocol (17), content or limit changed. Budgets are neither met nor revised;
every miss has a P11 owner. [Results](parity/economy-capacity-results.json). P8-28 moved the unmeasured items to P11-PERF and corrected the small instrument-scale labels (below); see [P8 acceptance](web-parity-p8-acceptance.md).

## Method

`TerrainTransportProbe --economy-capacity small|medium <dir> [days] [fixture] [--no-scale] [--loan-due]`
(`tools/TerrainTransportProbe/EconomyCapacity.cs`) starts from the accepted P7-32 fixture
(`CityCapacity.Run(..., acceptOnly: true)`, small 64x64x16, medium 128x128x32, seed 3) and, through production
operations only:

- runs Friday 23:00 to Monday 10:30 unloaded (the stock market is open on every mixed world, ECON-D037);
- places stadiums with the special-structure tool (best station reach first; **medium 8**, reach 1–3 stations each),
  opens counter loans/deposits, explicit-term loans (warning 20 min, due 31 days) and deposits (9 days, renewing)
  through the production bank timers (**medium 288 + 288**), and buys one share in every company (**71**);
- runs the production minute with a per-minute class and cost record, a daily census, a day-36 purchase of up to 64
  listed subsidiaries and reopened twins (days 9/30/60/90);
- times the production `SessionHost` quotes, commands and reports on the loaded world;
- scales bank instruments to the wire limit (8,192) and times their timer bursts (`--economy-burst` for burst scaling).

`EconomyCapacityTests` pins the small scene (stadium, 144 instruments, 16 holdings, 12 days, exact reopen).
`web/tests/browser/economy-capacity.spec.ts` (shared capacity suite plus economy panels) is written
and was **not run**. Host: MacBookPro18,2 (M1 Max, 64 GiB), .NET 10.0.402, Release.

## Budgets (ECON-CAP-*, set here; the 400 ms/16 MiB/100 ms figures are the earlier capacity budgets)

| Id | Budget |
| --- | --- |
| ECON-CAP-TICK | every minute class ≤ 400 ms (slowest clock); loaded plain minute ≤ 1.25× unloaded |
| ECON-CAP-BURST | a minute where all timers fall due ≤ 400 ms (budget load: 256 + 256 instruments) |
| ECON-CAP-SIZE | save and join packet ≤ 16 MiB |
| ECON-CAP-COMMAND / REPORT | server-side command and report p95 ≤ 100 ms |
| Budget load | 8 stadiums, 32 + 256 loans and deposits each, 71 holdings, 64 subsidiaries |

## What was measured

**Medium, 15 loaded days (to Y1-01-23).** Loaded save 6.8 MiB (7.3 MiB at fill), flat (+~1 KiB/day; account journal at
its 8,192 window). Per-day minute p50 16–33 ms (unloaded P7-32 medium 16.7), p95 107–121 ms. Plain minutes 17 ms;
city-hour and stock minutes 230–240 ms p50; midnight 372 ms; maxima 359–439 ms and one 911 ms (day 17); 4 minutes over
400 ms. 16 companies were listed by day 22. No game had been played, and no twin completed.
**Medium burst scaling** (instruments opened in one minute, all warnings at +30, all deposits due at +90): 512 → 1.0 s,
2,048 → 3.6 s per burst minute; the minutes between stay near 100 ms (train movement).

**Small city, instrument scale** (EXAV-CITY-S; single-run, from an earlier probe revision, the scale code is unchanged):

| Instruments | Save | Reopen | Packet | Plain minute p50 | Repay command p50 |
| --- | --- | --- | --- | --- | --- |
| 32 (labelled 128) | 2.4 MiB | 38 ms | 2.3 MiB | 0.56 ms | 11.8 ms |
| 1,952 (labelled 2,048) | 4.0 MiB | 81 ms | 3.5 MiB | 8.5 ms | 30 ms |
| 8,096 (labelled 8,192, the wire limit) | 8.0 MiB | 177 ms | 6.5 MiB | 40.6 ms | 105 ms |

At 4,096 + 4,096: warning burst 18.4 s, deposit-due burst 14.8 s, loan-only run's due minute 5.6 s (31-day run p50 17 ms).
**P8-28 correction.** The probe recorded an 8,193rd instrument as admitted by `ValidateAdmission`, save and reopen. That was a probe bug, not a limit hole. In small mode the fill loop advanced its counter by 64 after opening only 16, so the rows labelled 128, 512, 2,048 and 8,192 instruments (64/256/1,024/4,096 per kind) held 32, 416, 1,952 and 8,096 (16/208/976/4,048 per kind). The "8,192" world therefore held 8,096 instruments, and the extra one was the 8,097th. The labels in the results record are as measured; read them with this correction. The medium targets are multiples of 64 and were unaffected. The loop now advances by the number it opened. `EconomyCapacityTests.BankAssetLimitRefusesTheNextInstrument` shows that exactly 8,192 instruments save and reopen, and that the next one is refused (`saveTooLarge`) by admission and by the writer (`EconomyWire.ValidateLimits`). The small rows above keep their measured values under corrected labels; the 4,096 + 4,096 burst figures below are really 4,048 + 4,048. They were not re-measured. Commands on the
loaded small city: stock buy/sell, bank deposit/borrow/repay/cancel 12–15 ms; reports ≤ 1.3 ms cold; a bank quote at 8,192
instruments 11 ms cold; join packet 2.8 MiB at 144 instruments.

## Findings (all P11)

- **ECON-CAP-001** per-minute cost grows linearly with open instruments (pending timers): about 5 µs per instrument per minute.
- **ECON-CAP-002** due bursts are linear and miss ECON-CAP-BURST above about 150 instruments sharing a minute (2 ms each on medium, 4.5 ms small).
- **ECON-CAP-003** the loaded medium minute classes sit at or over 400 ms (midnight 372, hourly up to 439); the unloaded medium midnight already did (435, P7-32).
- **ECON-CAP-004** size is inside budget in the measured cases; a year of growth and 8,192 instruments on medium are unmeasured.
- **ECON-CAP-NOTRUN** not measured: the 90-day run and April rollover, subsidiary purchases (planned day 36), game days with many stations in reach
  (the P8-20 uncapped-crowd question), medium twin continuation, medium 8,192-instrument scale and loan-due, and Chromium.
  The probe covers them; reproduce with the command above (about 3 hours for medium).
