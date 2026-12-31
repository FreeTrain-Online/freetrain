# Wire protocol 20

## Protocol 20 (compact train traffic)

**Protocol 20 and Save 16 are current**; saves are unchanged. On a long-played map
most of every live delta repeated what moving trains had not changed. Mixed deltas
now name the change instead of the row:

- **Cars on voxels.** With a fleet before and after, a voxel whose only change is
  `traffic.car` is not listed in `mixedPatch.voxels`. The client places each car from
  the target fleet: the cars that are inside the map, at their location.
- **Train moves.** `mixedPatch.fleet.changes.moves` lists the trains that kept their
  identity, assignment and car order. A move has the train `id` and target `revision`,
  the changed members of `state`, `passengers`, `boardingOrigin`, `forwarding`,
  `moveCount` and `stopCallCount`, and `cars`: one entry per car in train order, `[0]`
  when unchanged, otherwise `[revision advance, x, y, z, heading]`, with the countdown
  appended for a car outside the map. Any other train change is a complete
  `trains.upsert` row. A train is never in both lists.
- **Entity revisions.** `entityRevisions` holds two parallel lists, `ids` and
  `revisions`, for entities whose revision advanced and nothing else changed.
  `entities` lists every other changed entity in full. A revision must advance.
- **Queue order.** `mixedPatch.queue.pending` has no `order`. The queue is always
  ordered by due minute, then `order`, and the client restores that order.
- **Stocks.** `mixedPatch.economy.changes.stocks` is `replace` or `changes`. A company
  row names only its changed members, so `daily` and `monthly` are sent only when they
  roll. A new company has every member.
- **Train motion.** A `trainMotion` step has the train's `reversed`, its car IDs in
  `cars`, and six numbers per car in `path`: the x, y, z and heading the car left, the
  heading it moved with, and the heading it will leave the arrival voxel with. The
  arrival voxel follows from these. On a junction, the leading car's last number is
  provisional (straight ahead) until its next step records the exit taken. `slopes`
  has two numbers per car, departure then arrival: climb × 2 + level on a slope voxel,
  else −1; it is absent when no car touches a slope. Empty `cars` still marks a discontinuity.

The client expands every compact member and then applies the same validation as before.
Snapshots keep complete rows; only their `trainMotion` has the new form.
`departureBell` keeps its shape, but bells now wait for the next publication slot
(at most 200 ms) instead of adding a publication of their own. Protocol 19 clients
receive HTTP 426; deploy the server and web client together.

## Default departure bell (additive)

On 25 December 2026 Protocol 20 and Save 16 gained optional fields without new version
numbers. Deploy the server and web client together: an older client does not know them.

- `mixed.defaultBell` is the world's default departure bell. When absent, it is the
  standard bell. In a delta it is a field patch, like the other mixed fields.
- `ownBell` on a platform is written only as `true`: a player chose the standard bell
  itself. Otherwise a platform with the standard bell rings the world's default.
  `editPlatformProperties` accepts the same optional member.
- `configureDefaultBell` has `expected` (the bell the Owner saw) and `bell`. It is
  Owner only (`notAuthorized`); a changed current bell is `staleRevision`.
- `departureBell` events carry the bell that rings, after the default is applied.

## Hard bankruptcy (additive)

On 26 December 2026 Protocol 20 and Save 16 gained optional fields without new version
numbers. Deploy the server and web client together: an older client does not know them.

- `mixed.accounts.hardBankruptcy` in a save, and `hardBankruptcy` in the live projection,
  are written only as `true`. When absent, bankruptcy adds funds as before. Unlike
  `defaultBell`, a patch always carries the current value: absent means off.
- `configureBankruptcy` accepts an optional boolean `hardBankruptcy`; absent keeps the
  current rule. It is Owner only, and `operationUnavailable` when funds are already zero.
- Under the rule, a journal entry whose payment exceeds the funds has `topUps` 0 and
  `cashAfter` 0, and so has every entry after funds reached zero.
- The game is over when the rule is on and cash is zero. The clock stays paused, and every
  command is rejected with the new code `gameOver`. Saves and loads still work.

## Road accessories (additive)

On 29 December 2026 Protocol 20 gained an optional field and Save 16 a new kind of
accessory, without new version numbers. Deploy the server and web client together: an
older client does not know them.

- A `RailwayQuery` with `infrastructure` `accessory` places (`lay`, with `accessoryType`, a
  RoadAccessory contribution ID) or removes (`remove`, without it) the road accessory at one
  road voxel. Both are free.
- Its rejections are `roadAccessoryTarget` (no road), `roadAccessoryNotFound`,
  `accessoryOccupied` (a crossing, pole or car holds the slot) and
  `unavailableRoadBinding`. An accessory replaces another accessory.
- Track or road that would make a level crossing under one is `roadAccessoryCrossing`.
  Removing a voxel's road also removes it, as an `accessory` loss.
- In a save it is an `AccessoryComponent` without `color`. `direction` is its sprite axis,
  0 E–W and 1 N–S: ExAV numbers these the other way round from a DummyCar.
- Only optional packs declare RoadAccessory contributions. Prepare such a pack again with
  loader 21 or later: one prepared earlier loads, but offers no road accessories.

## World information (additive)

On 31 December 2026 Protocol 20 and Save 16 gained optional fields without new version
numbers. Deploy the server and web client together: an older client does not know them.

- `author` (up to 128 characters) and `description` (up to 2,000, with line feeds) stand beside
  `name` in `packedTerrain` and in the live `terrain`. They are absent when empty.
- `configureWorldInfo` has `expected` (the three texts the Owner saw) and `info`. It is Owner only
  (`notAuthorized`); different current texts are `staleRevision`. The server trims the texts.
- A terrain delta carries `info` only when a text changed. It replaces all three: an absent
  member is an empty one. Only the session revision advances.
- `provenance.requestJson` keeps the name the world was created with, so it can differ from `name`.
- The three creation previews accept `author`.

## Weather (additive, STRETCH-WEATHER)

Protocol 20 and Save 16 gain an optional authoritative weather state without new version
numbers. Deploy the server and web client together: an older client does not know it.

- `mixed.weather` in a save and in `LiveMixed` carries `{ "kind": "clear" | "rain" | "snow", "changedMinute": "<int64>" }`.
- When absent (including saves from earlier Save 16 worlds or newly created Clear worlds at
  `changedMinute: 0`), the weather is `clear` since minute `0`.
- In a `LiveMixedPatch`, `weather` is a field patch (`set` / `clear`) emitted only when
  weather changes (evaluated deterministically every 6 in-game hours from the world seed and
  clock minute, without touching the 10 pinned `RandomStreams`).

## Waiting passengers (additive, STRETCH-PLATFORM-PASSENGERS)

Protocol 20 gains an optional live-only list without a new version number. Deploy the
server and web client together: an older client does not know it.

- `LiveMixed.waiting` is an array of `{ "stationId": "<int64>", "count": <int32> }`: how many
  passengers would board at each station now, before a train's capacity limits them. Only
  stations where somebody waits are listed, each once; when nobody waits the field is absent.
- In a `LiveMixedPatch`, `waiting` is a field patch (`set` / `clear`) of the whole list. It
  changes on the hour, with the weather, and when a train boards or unloads.
- It is derived from station demand and is never part of a save, so Save 16 is unchanged.
- The client turns the counts into silhouettes on the platforms. How fast a crowd gathers and
  where each person stands is presentation only and is not sent.

## Signals that hold a train (additive, STRETCH-TRAIN-SIGNALS)

Save 16 and Protocol 20 stay; the fields are optional and absent when empty. An older
server refuses a save that has them.

- `mixed.signalLinks` lists `{ "signal": Position, "point": Position }` pairs, sorted by
  signal, then point, without repeats, at most 4,096. `signal` holds a pass-monitor
  signal and `point` a monitoring point. In a `LiveMixedPatch` it is a field patch of
  the whole list. A change advances `geometryRevision`.
- `mixed.routeReservations` lists `{ "trainId", "voxels" }` rows, sorted by train, at most
  128. `voxels` is the track up to the next block signal, in driving order, 1 to
  1,024 positions. A position belongs to one row at most. In a `LiveMixedPatch` it is a
  row patch by `trainId`.
- `mixed.signalQueue` lists the trains held at block signals, in the order they came, at most
  128 and without repeats. It is written to saves only; live messages do not carry it.
- The `linkSignal` command (`signal`, `expected`, `points`) replaces the points one signal
  watches, at most 64. `expected` is the list the player started from; `staleRevision`
  answers when it no longer matches. Other refusals are `signalNotFound`,
  `monitoringPointNotFound`, `invalidInput` and `notAuthorized`.
- `POST /api/railway/signal` takes a `SignalStatusQuery` and returns a `SignalStatus` for a
  block signal: `cars` that fit behind it, the train standing at it (`trainId`, or
  null), the trains it waits for
  (`waitingFor`: those in the way, or the one that goes first), the length of its route and whether the
  route found its next signal (`complete`). It changes nothing.
- A held train has the state `stoppingatsignal` and changes once, not every minute.

Fixtures: [`command-link-signal.json`](fixtures/command-link-signal.json) and
[`signal-status.json`](fixtures/signal-status.json).

## Save 16 (compact city heat)

Save 16 kept Protocol 19 unchanged. A save's `mixed.city.heat` keeps
`horizontalSize` and `verticalSize`, but `q`, `back` and `rho` are each one base64
string instead of an array of numbers. Each holds every buffer cell's exact Single
bit pattern: the bits minus a prediction (wrapping unsigned 32-bit), split into four
byte planes (all low bytes, then the next, …), compressed with Brotli. `q` and `rho`
predict from the previous cell in index order (0 before the first); `back` predicts
from `q` at the same cell, since it holds the previous diffusion step's `q`. A
decoded buffer must have exactly (horizontalSize + 2) × (verticalSize + 2) cells.
Snapshots and deltas keep JSON number arrays; only saves use this form. As decimal
JSON a long-played 1500×1090 map's heat reached about 70 MiB; it is now at most a
few MiB, and the three buffers are bounded by map size inside the 256 MiB state
limit rather than counted in the 16 MiB mixed-section cap. Save 15 files are refused
as `incompatibleSave` and kept under `historical/save-v15`. Canonical Save 16 uses
`save-v16.schema.json` and `saves/*-v16.json`.

## Protocol 19 (STRETCH-ROAD-CARS)

STRETCH-ROAD-CARS made Protocol 19 and Save 15 current. ExAV's DummyCar
contribution binds the shared Traffic accessory slot: an `AccessoryComponent` gains
`color`, present exactly for a DummyCar (its colour variation; `direction` is its
sprite axis, 0 N–S and 1 E–W). The bundled catalog adds the port-original road-car
plugin (28 DummyCar types with eight colours each), so worlds name the new catalog
`acf534f4…`. A `RailwayQuery` with `infrastructure` `car` places (`lay`, with the
DummyCar `carType` and `carColor`) or removes (`remove`, neither field) the car at one
road voxel; both are free. Its rejections are `carTarget` (no road), `carNotFound`
and `accessoryOccupied` (a crossing, pole or road accessory holds the slot). Removing
a voxel's road also removes its car, as an `accessory` loss. Protocol 18 clients
receive HTTP 426; Save 14 files are refused as `incompatibleSave` and kept under
`historical/save-v14`. Canonical Save 15 used `save-v15.schema.json` and
`saves/*-v15.json`, now under `historical/save-v15`. See [road extensions](../doc/parity/parity-road-extensions.md).

## Protocol 18 (P9-04 to STRETCH-ROAD-CARS)

P9-04 makes **Protocol 18 current**; Save 14 is unchanged. `PlaybackRate` admits `8`,
ExAV's 最高速 (Fastest) as the fixed 8× preset of P9-D004, beside 0.125/0.25 (viewing
presets) and 0.5/1/2 (ゆっくり/普通/高速). `setPlaybackRate` stays Owner-only and
revises the session without advancing the clock; the rate is never saved, and a world
replacement or restart starts at 1. Snapshots and deltas carry the confirmed rate, which a
protocol 17 client cannot validate, so protocol 17 clients receive HTTP 426. No command,
read or save shape changes otherwise. See [clock speeds](../doc/parity/parity-workflow-clock.md).

## Protocol 17 (P8-16–P9-03)

P8-27 reconciles the [economy operations and delivery evidence](../doc/parity/parity-economy-delivery.md) without a wire/save revision. Protocol 17 and Save 14 were current.

P8-16 makes **Protocol 17 and Save 14 current**. The economy's `stocks` gains the
required `news`: the newest 16 fired economic events, oldest first, each a `StockNews`
with `sequence`, `minute`, `event` and `lines` (`key` and `names` tokens `economy`,
`business`, `company`, `and`, `others`; ECON-D039). `tradeStock` is admitted only while
the market is open (weekdays 09:00–17:00, ECON-D038): outside hours the `company` quote's
`reason` is `operationUnavailable`, a review held across the close is `staleRevision`
and a trade on a closed quote is `operationUnavailable`. Protocol 16 clients receive
HTTP 426; Save 13 files are refused as `incompatibleSave` and kept under
`historical/save-v13`. See [stock panels](../doc/parity/parity-economy-stock-panels.md).

P8-21 adds, within protocol 17, the read-only `POST /api/economy/balance-sheet`. It
takes the sales report's `AccountReportQuery`, uses the same fence, and returns a
`BalanceSheet`: `cash`, the asset lines `deposits`, `securities`, `subsidiaries`,
`land` and `trains`, and `loans`, each a `BalanceSheetLine` (`amount`, `count`), plus
`assets`, `liabilities`, `net`, the journal cursor and the observed revision and
minute. Line amounts and totals are `WideMoney`: Int128 canonical decimal strings,
so the report never throws. Snapshot, delta, command and save shapes are unchanged.
See [computed balance sheet](../doc/parity/parity-economy-balance-sheet.md).

P8-17 adds, within protocol 17 and Save 14, the provider `input` value `city-stadium` (the
soccer stadium's special listener: always `special`, `landValue` 0, sizes 1,
`StadiumPopulation` equal to the stadium's `base`/`entering`) and admits the stadium
definition as a city structure (no `subsidiary`, caller `legacyplayer`). `editFixedCity`
places it (cost 0; the price is booked at completion) and removes a completed one (cost
30,000,000). Worlds carrying either name the new catalog `0d444d7e…`. See
[stadium construction](../doc/parity/parity-economy-stadium-construction.md).

P8-19 adds, within protocol 17, the `renameStadium` command (`ownerId`, the drafted
`stadiumName` and `teamName`, and `expectedStadiumName`/`expectedTeamName`, the confirmed
names the draft was edited from, `null` when unnamed). It is free and draws nothing.
Names are trimmed; an empty name is stored as `null` (unnamed); more than 256 characters
or a control character is `invalidInput`. A peer's rename since the draft, or a removed
stadium, is `staleRevision`; game phases do not stale it. Snapshot, delta and save
shapes are unchanged. See [stadium properties](../doc/parity/parity-economy-stadium-properties.md).

## Protocol 16 (P8-08–P8-15)

P8-08 changes the live projection, so **Protocol 16 is current** (Save 13 is
unchanged). The new `configureBankruptcy` command sets the shared bankruptcy
increment: `expectedIncrement` and `increment`, Owner only, exactly 10000000000,
100000000000 or 1000000000000. `liveMixed` gains the required `bankruptcyIncrement`
and `rescues`, the newest (at most 16) retained journal entries that needed rescues,
oldest first, each an `AccountRescue` with its own increment. `mixedPatch` always
carries `bankruptcyIncrement`; `rescues`, when present, replaces the list. A
settings-only change advances the session revision but not `geometryRevision`.
Protocol 15 clients receive HTTP 426. See
[bankruptcy settings and notification](../doc/parity/parity-economy-bankruptcy.md).

P8-10 adds, within protocol 16, the read-only `POST /api/economy/subsidiary-market`:
the sales report's `AccountReportQuery` returns a `SubsidiaryMarketReport` with the
market window's two lists as `SubsidiaryQuote` rows. `sell` holds every owned company
(city structure order) and `buy` the listed companies, newest listing first, as of the
observed revision and minute. It issues no quote: a trade still reviews one company
through `/api/economy/preview`. Snapshot, delta, command and save shapes are unchanged.
See [subsidiary trading](../doc/parity/parity-economy-market.md).

P8-15 adds, within protocol 16, the `tradeStock` command: an `EconomyQuery` with subject
`company`, `action` `buy` or `sell`, a positive integer `amount` in trading units of 100
shares and `expectedPrice` (the quoted unit price). It spends or earns
`amount*price` plus or minus the 1% truncated commission under Others and moves the
price by `price*amount/total`. The session refuses a moved price as `staleRevision`, and
more units than float or are held, more than the cash MAX allows, or a stored price out
of range as `operationUnavailable`. There was no trading-hour gate until P8-16. Snapshot, delta and
save shapes are unchanged. See [stock trading](../doc/parity/parity-economy-stock-trading.md).

P8-11 adds, within protocol 16, the bank. `EconomyQuery` gains the subject `bank`
(id `1`), whose `EconomyPreview.bank` is the counter: status, next opening, debt limit
(the amount), totals, the 1/3/5-year rates, and each loan and deposit's `amountToday` and
`amountDue`. Four commands carry that query. `borrowBank` and `depositBank` take
`years` (1, 3 or 5) and a positive `amount`. `repayBank` takes ordered unique `loans` and
an `amount`. `cancelDeposit` takes `deposits`, `mode` (`now` or `atMaturity`) and
`expectedAmount` (the payout; 0 at maturity). Bank records keep `closed`, but it must be
`false` (ECON-D036). Snapshot, delta and save shapes are unchanged. See the
[bank domain](../doc/parity/parity-economy-bank.md).

P8-09 adds, within protocol 16, the `tradeSubsidiary` command: an `EconomyQuery`
with subject `subsidiary`, `action` `buy` or `sell` and `expectedPrice`. It buys a
listed company or sells an owned one at its current market price under the
Subsidiaries genre. `SubsidiaryQuote` gains `profit`, `sales` and `cost` (signed).
Snapshot, delta and save shapes are unchanged. A city world without economy state is
the empty market: subsidiary previews work in it, and the `economy` section attaches
with its first listing or trade. See the [subsidiary market](../doc/parity/parity-economy-subsidiaries.md).

P8-07 adds, within protocol 15, the read-only `POST /api/economy/account-history`:
the same `AccountReportQuery` returns an `AccountHistoryReport` with each genre's
visible 31-day and 12-month sales and expenditure windows (`daysAgo`, `monthsAgo`;
index 0 is one day or month ago) as of the observed minute. It is additive (no save,
snapshot or `AccountReport` change). See the [daily and monthly histories](../doc/parity/parity-economy-history.md).

P8-06 adds, within protocol 15, the read-only `POST /api/economy/accounts`: an
`AccountReportQuery` (expected epoch/revision/minute, optional `latest`) returns an
`AccountReport` with cash, the bank debt total and each genre's six source sales and
expenditure totals as of the observed minute. It is additive (no save or snapshot
field changes). See the [account summary report](../doc/parity/parity-economy-report.md).

P8-05 adds the economy component (Economy format 1): the subsidiary market, the
bank, the stock market and soccer stadiums with their exact callbacks, in saves
(`mixed.economy`), live snapshots (`liveMixed.economy`) and deltas
(`mixedPatch.economy`: subsidiaries and bank replaced whole, `stocks` as a field,
stadium rows keyed by owner id). Every economy callback joins the one saved queue.
`POST /api/economy/preview` returns a read-only `EconomyPreview` quote for an
`EconomyQuery` subject (`subsidiary`, `loan`, `deposit`, `company`, `stadium`), and
the `investStadium` command spends the stadium upkeep cost. A due economy callback
without a reviewed consumer halts with `economyConsumerUnavailable`. That changes the
format, so **Protocol 15 and Save 13 are current**. Save 12 returns `incompatibleSave`
without conversion; its fixtures and schema are retained under `historical/save-v12`.
Back up Save 12 volumes before deploying. Worlds without economy state differ from
Save 12 only in `saveVersion`. See the [economy transport contract](../doc/parity/parity-economy-transport.md).

Protocol 14 (P8-03) added the soccer stadium account genre (below).

P8-03 adds the soccer stadium's account genre `{2669F15B-66F2-4c77-8A48-1A20783EB9F5}`
as the fifth genre (registration order: rail, road, subsidiaries, others, soccer team).
Both genre enums gain it, and the account baseline `history` now holds exactly five
entries. That changed the format to Protocol 14 and Save 12 (now historical).
Save 11 returns `incompatibleSave` without conversion; its fixtures and schema
are retained under `historical/save-v11`. Under the current-format-only policy a
protocol 14 server starts fresh over a Save 11 checkpoint and reports it rejected,
so back up Save 11 volumes before deploying. See the [economy state contract](../doc/parity/parity-economy-state.md).

P7-33 reconciles the [city operations and delivery evidence](../doc/parity/parity-city-delivery.md) without a wire/save revision. Protocol13 and Save11 are current; city ownership, construction, producers, heat, development plans and settings persist in Save11.

Protocol 13 changes `liveMixed.journalCursor` and `mixedPatch.journalCursor` from a bounded
integer count to a `Counter` string holding the last booked account sequence, and adds the
optional `accounts.baseline` (see [Account journal](#account-journal)).

The historical protocol 11 made unchanged city heat a delta reference and reduced repeated
client validation and static renderer invalidation. Server and client must be
updated together; earlier protocol clients receive HTTP 426. Saves remain Save 11.
See [live performance changes](../doc/developer/web-live-performance.md).

P7-05 adds strict city state, producer provenance and construction cancellation
through **Save11/protocol10**. See the [city boundary](../doc/parity/parity-city-transport.md).
Earlier P5/P6 sections retain their recorded implementation versions.

At P6-27, the port reconciled the [station operations and delivery evidence](../doc/parity/parity-station-delivery.md) without a wire/save revision. Station graphs, provider/listener inputs, passengers, statistics and pending callbacks persisted in Save10; committed departure effects are live-only and never replayed from saves. Historical protocol8 evidence below retains its recorded scope.

`schema.json` is the canonical draft-07 schema for current wire messages and spatial queries. `$defs` are referenced explicitly; custom formats `int64` and `uint63`
mean canonical decimal strings within signed Int64 or nonnegative Int64 bounds.
Validators must register these formats (see `web/tests/contracts.test.mjs`).
Strings forbid leading zeros, plus signs, whitespace, and negative zero. World
coordinates and counts are bounded JSON integers; money, ticks, epochs,
revisions, input order, and event order are decimal strings. Consumers compare
those using `BigInt` or `long`, never lexicographic or floating-point ordering.

Versions are independent: protocol **16**, default content `reference-spatial-content-2`, canonical **Save 13**. Online prototype Save 1 is retired. The explicit historical regression harness still identifies `prototype-content-1`.
Join conveys server incarnation, participant/session identity, server-assigned role,
epoch and initial snapshot. A `metadataOnly=true` HTTP bootstrap returns `sessionOffer` without world geometry; large-world bootstrap always uses this bounded offer. Commands cannot choose participant identity or authority.

Commands carry request ID and expected epoch; rename/controller/removal carry
expected revision. `accepted` means committed and includes application sequence,
tick and revision. `rejected` carries a stable code and string arguments. Deltas
include base/new revision and explicit removals, independently tracked per peer.
Request receipts are scoped to participant and server incarnation; connection loss
never causes automatic replay. Reusing a request ID for another payload is rejected.

Train DTOs include nullable `controlLease` with participant ID, lease ID and server
UTC Unix-millisecond expiry (decimal string). `acquireControl` acquires/renews a
five-second train lease; `releaseControl` relinquishes it. `setController` and
`controllerInput` require the current lease ID. Other holders receive `controlBusy`;
stale/unowned tokens receive `leaseRequired`. Input renews a lease. Disconnect,
release, expiry or load clear input; a new lease resets input sequence ordering.
`inputReset` clears only the sender's inputs and carries no global pause flag.

Protocols 1 and 2 are rejected with HTTP 426; deploy matching static and server artifacts.

Online prototype Save 1 is unsupported. The current schema and generated types
contain no Save 1 model. Historical data is kept only under `historical/save-v1`
and the archived implementation. The runtime rejects unsupported input with
`incompatibleSave`. Canonical Save 16 uses `save-v16.schema.json` and `saves/reference-v16.json`; the codec additionally validates topology, clock ranges, bound scheduler actions and the complete versioned random bank. Only the current format is supported during parity iteration; Saves 1/2/3/4/5/6/7/8/9/10/11/12/13/14/15 return `incompatibleSave` without conversion. Retired schemas and rejection fixtures live under `historical/save-v1`, `historical/save-v2` `historical/save-v3` and `historical/save-v4`. Prototype writes remain unavailable. See the
[owner-directed policy](../doc/parity/parity-runtime-policy.md).

Run from the repo root:

```sh
deno task --cwd web generate:contracts
deno task --cwd web test
dotnet test FreeTrain.Online.slnx -c Release
```

Commit generated TypeScript alongside schema changes. C# records in Contracts
and Persistence must round-trip the same fixtures without dropping/adding fields
or changing numeric values. The C# JSON reader enforces required constructor
arguments and disallows unmapped fields; the server additionally validates command kinds, counters and input at its boundary.
Complete saves are validated before replacement. TypeScript
compile-time types alone do not validate messages from a server.

Existing bounded queues, receipt retention, resync,
compatibility/access checks and persistence behavior remain the foundation.

`POST /api/leave` revokes the caller's login credential and disconnects its socket.
It is idempotent and uses the same origin protections as other API operations.
The configured access key remains usable through `POST /api/access`. Bootstrap
returns HTTP 401 after leaving, including in local mode; the response indicates
whether an empty key can deliberately rejoin as a local Owner. Login credentials
are opaque random values retained in a bounded, eight-hour server registry.

The default world identity is `reference-spatial-4` / `reference-spatial-content-2`
with the exact required-pack descriptor in `canonical-profile.json`. Join, snapshots
and deltas carry this identity. The map uses `hv` H/V storage dimensions and track
shapes `normal0`..`normal11`, matching source `RailPattern.singlePatterns` indices.
The asset-free reference pack is not the complete game catalog. Tick is absolute source minutes (initially 130080); revision advances for time and
pause changes. Cash stays zero; each rail has a stable entity ID and an explicit
occupied footprint. There are no trains, stations or buildings yet. The world starts
paused. See [P1-02](../doc/parity/parity-clock.md).

When a running canonical world cannot commit its next minute, the host rolls the
minute back, pauses, and adds an optional `haltReason` to snapshots and deltas:
`cityConsumerUnavailable`, `controllerUnavailable`,
`minuteRejected`, `clockLimit`, `moneyLimit` or (protocol 15) `economyConsumerUnavailable`. Every read carries it until a successful Run or
minute, or a world replacement, clears it. A failing Step on an already paused world
publishes no revision. Its `operationUnavailable` rejection instead carries the
cause as `arguments.reason`. The field was added within protocol 12 and is never saved.

Money stays within signed Int64 (ECON-D033). A command or quote whose booking would
take cash, rescue totals or genre history past that range is refused atomically with
the rejection code `moneyLimit`; previews report it as their `reason`. A scheduled
booking that would do so rolls the minute back and halts with `haltReason`
`moneyLimit`, so players can spend funds before running again. ExAV instead wrapped
cash negative. Both enum values are additive within protocol 13.

A world holds at most 8,192 objects: every building, station and platform, and every
voxel of city ground, road and track. Loading refuses more. A command that would pass
the limit is refused with the rejection code `worldObjectLimit` (additive within the
current protocol), and city development stops by itself at 7,000.

`prototype-profile.json` / `prototypeXY` remain explicit historical regression data.
Unknown identities block reveal. Clients can advertise multiple installed content
versions with repeated `contentVersion` query parameters; the server requires its
actual version to occur in that list and always publishes its exact identity.

Wire train `heading` and each `carHeadings` entry are integer indices 0..7
(N, NE, E, SE, S, SW, W, NW). Prototype adapters explicitly map old cardinal values
onto 0/2/4/6. Save 1 is rejected rather than adapted to the new representation. The
browser validates car counts/headings and the selected installed profile before
applying reads. Source canonical geometry has shared fixtures separate from that
compatibility world. Protocol-2 originals are preserved in `historical/v2`.

`POST /api/spatial/preview?protocolVersion=12&contentVersion=reference-spatial-content-2`
accepts a `SpatialQuery` and returns a `SpatialPreview` (both defined in the schema).
Any authenticated role can use it. Expected epoch, position, nullable anchor and
snap 0/4/8 select a checked read-only calculation. The result carries world
identity/revision, snapped position, bounds, projection, optional storage,
heading and distance. It never reserves cells, changes state or approves a later
construction commit. Invalid/overflow input is 400; stale epoch is 409.

Canonical snapshots include `entities`; tracks refer to their `entityId` (positive
Int64 decimal strings). Entity definitions are exact `{packId, contributionId,
recipeId}` references; anchors plus footprint offsets identify occupied voxels,
including invisible ones. Entity value, ownership and silent reclamation are
separate fields. Canonical deltas include changed `entities` and
`removed.entityIds`, with base/new revision and identity checks before application.
The historical prototype omits these fields. Optional schema fields preserve the
common protocol-3 envelope; exact ruleset dispatch enforces their presence for
canonical reads. Unknown or inconsistent graphs block reveal.

Save 13 also stores `spatial.nextEntityId`; removed IDs are never allocated again.
The allocator is private durable state and is absent from public reads. See
[P1-04](../doc/parity/parity-spatial-contracts.md) for source mapping
## Compact mixed publications

The server negotiates protocol 16 before a join. A mixed snapshot carries `liveMixed` with the railway, fleet, station, city and economy graph, callback metadata, journal cursor, bankruptcy increment and rescue receipts. Cash is in the snapshot or delta envelope. Save 13 still contains the retained account journal, its baseline and all three heat buffers. Land values continue to come from the authoritative land preview.

A mixed delta carries `mixedPatch` for exactly the envelope's `worldEpoch`, `baseRevision` and target `revision`. Its `geometryRevision`, `nextEntityId` and `journalCursor` describe the target. A missing patch member reuses the corresponding predecessor. Keyed arrays use `upsert`, `remove` and, when needed, a complete target `order` (never for the queue, see [Protocol 20](#protocol-20-compact-train-traffic)). The order key is the record ID, the queue handler ID, or the composite key documented in the shared decoder. Removing a row requires its existing key. An optional section can be attached or cleared using `replace.value`, with a null value representing a clear. Nested field wrappers use the same null convention.

The decoder checks the envelope before patching, rejects duplicate keys and invalid orders, and validates the reconstructed graph and its successor invariants before painting or exposing state. The journal cursor is the last booked sequence and is monotone within an epoch. A fixed cursor requires a fixed balance. Save load replays the retained journal from its baseline and validates the heat buffers.

Mixed joins, resync and world replacement all use the same live projection. A catch-up delta over the ordinary encoded byte limit uses a size-checked complete snapshot on the same ordered stream. Historical `mixed` snapshots and `mixed` / `cityHeatBaseRevision` deltas remain available to the offline fixture decoder.

### Rollout

Back up the Save 11 volume and deploy the server and its matching bundled web client together. Publish the same client build to any separately hosted frontend and refresh cached clients when switching. Protocol 11 peer negotiation returns HTTP 426. Restarting the paired protocol 11 deployment against the Save 11 volume is the rollback path.

s and limits.

## Applied state credit

The browser opts in with `appliedRevisions=true` on the WebSocket URL. The
server confirms the extension with `join.appliedRevisions: true`. After it has
validated and published a join, snapshot or delta, the browser sends
`{"type":"stateApplied","worldEpoch":"2","revision":"10"}` with the exact epoch
and revision it applied. A packed state receives one acknowledgement after
complete assembly. The server permits one outstanding state and requires this
credit before it sends the next state or a dependent result or effect. The
browser starts issuing commands after publishing and acknowledging the join.
The server rejects early commands with a `synchronizing` receipt.
Peers that do not opt in use socket send completion as their predecessor and
receive the original join shape.

A peer keeps one replaceable target plus a bounded FIFO of command results and
ordered effects. Revisions may skip between barriers. Each delta uses the
previous delivered state as its exact base. Resync replaces the pending state
with a coherent snapshot and its effects baseline. Pending command receipts
remain associated with their request IDs. A stalled peer or an exhausted
ordered queue closes that connection. The browser reconnects with backoff and
applies a fresh join.

## Refused connections

A participant holds one session socket at a time. Another connection for the same
participant, or one beyond the peer limit, is refused with HTTP 409. Browsers do
not show scripts that status, so the browser opts in with `refusalReason=true` on
the WebSocket URL: the socket is then accepted and closed at once, without a
message, with one of these codes:

| Close code | Reason | Meaning |
| --- | --- | --- |
| 4003 | `participantConnected` | This participant is already connected |
| 4004 | `sessionFull` | The session has reached its peer limit |

The client shows the reason and keeps retrying. The existing connection is not affected.

## Presence

The browser opts in with `presence=true` on the WebSocket URL. Such a peer
receives `{"type":"presence","participants":[{"participantId":"operator-1","role":"owner"}, …]}`
after its join has been delivered (or applied, with applied state credit), and
again whenever a participant connects or disconnects. The list is every peer
connected now, owners first, then operators and observers, each ordered by
participant ID. Changes are coalesced into one pending flag per peer, never
queued, so roster churn cannot exhaust the ordered output, and a peer always
receives the current list. Peers that do not opt in never receive it, so this
is an additive extension of protocol 18.

## Checkpoint status

The browser opts in with `checkpointStatus=true` on the WebSocket URL. Such a
peer receives `{"type":"checkpointStatus"}` after its join has been delivered
(or applied, with applied state credit), and again whenever the outcome of the
server's automatic checkpoint changes. `error` is absent while checkpoints
succeed; `saveTooLarge` means the world no longer fits the save bounds and
`checkpointFailed` covers every other failure. A failed checkpoint never stops
the server: the game stays in memory and the previous checkpoint file is kept.
Like presence, a change is one pending flag per peer, never queued, and peers
that do not opt in never receive it, so this is an additive extension of
protocol 19.

## World loading

Loading or importing a map is exclusive. While it runs, the simulation stops, no state is published, and
commands and queries are refused with `worldLoading`. The browser opts in with `worldLoading=true` on the
WebSocket URL. Such a peer receives
`{"type":"worldLoading","active":true,"participantId":"operator-1","source":"import"}` when it starts
(`source` is `save` or `import`) and `{"type":"worldLoading","active":false}` after the first state that
follows its end. The current status also follows every join. Changes are one pending flag per peer, never
queued, and peers that do not opt in never receive the message, so this is an additive extension of
protocol 20.

A successful load starts a new epoch as before. After a failed or cancelled load the previous world continues
in the same epoch, delivered as a full snapshot. Until then the server may have released that world's memory: a
peer that joins meanwhile gets a small stand-in world in the current epoch, which a client must not show.

## P3-04 terrain transport

`terrain-state-1` / `terrain-content-1` selects the exact bundled pack/hash in
`web/src/generated/terrain-profile.json`, generated from the prepared catalog alongside TypeScript contracts.
Reference and prototype snapshots omit `terrain`; terrain snapshots require it and
`entities`, and have zero trains/stations/buildings/tracks. Cells are H/V row-major;
quarter corners use explicit NE/SE/SW/NW fields. Forests carry exact definitions and
realized ordered tree positions/sprite indices. Spatial ownership/reusability/value
and allocator identity remain explicit. Snapshot terrain metadata includes the
original canonical request/provenance and authoring mode; actual edited state is loaded.

Terrain deltas carry indexed changed cells, upserted occupants and current water/mode/
geometry revision/allocator; `removed.entityIds` removes both entity and terrain payload.
The client validates the merged graph before exposing it. Name, dimensions and
provenance changes require an epoch replacement snapshot. Coalesced entity revision
advances are supported, allocator rewind and removed-ID reuse are rejected.

Save 13 supports reference, terrain or mixed railway profiles; Saves 1–12 are rejected without conversion.
Save/upload/assembled state have a 256 MiB limit; ordinary incoming commands remain 16 KiB. Large terrain snapshots and joins use `stateChunk` messages, with at most 48 KiB of payload per chunk, one transfer ID/epoch/revision, declared total/count/lengths and SHA-256. The payload has `message` (the scalar snapshot/join header) and `packedTerrain`. A client checks shape, structure, integrity, exact profile and complete geometry before atomic reveal. Duplicate/conflicting/stale/corrupt transfers fail closed; out-of-order chunks are assembled by index. Missing chunks expire after 30 seconds. One assembly per socket and two server state writers bound transient transfers; live changes coalesce until the snapshot writer finishes, then resume from the last queued revision.

Packed terrain uses `terrain-packed-1`: one byte per row-major ground cell, an interned definition table, 43-byte little-endian occupant headers and three bytes per realized tree. All Int64 values remain exact. The [capacity report](../doc/parity/parity-map-capacity.md) specifies the binary layout, resource bounds, current tested scenes and the later full-city qualification. The logical in-process snapshot and delta contracts retain explicit cells, occupants, ownership and geometry. Source algorithms and content identities are unchanged.

P4-05 adds `mixed-railway-1` / `mixed-railway-content-1`, the exact bundled railway
handler profile and `mixed` snapshot/delta component. Save10 `spatial.entities`
contains railway owners while packed terrain retains terrain owners; full snapshots
combine both. The mixed component is a complete bounded replacement including
booking journal, not an implicit patch. Snapshot chunks retain railway header
entities while packing only terrain. See the [maintained contract and initial
admission limits](../doc/parity/parity-railway-persistence.md). Save7 is retired
under `historical/save-v7`; protocol5 peers are incompatible.

## P4-09 normal-track query and command

The additive protocol8 `RailwayQuery` / `RailwayPreview` schemas and
`editRailway` command support [the Track task](../doc/parity/parity-normal-rail-tool.md).
Preview uses `/api/railway/preview`, permits read-only Observer access and echoes
the exact epoch/geometry/content-fenced query. Commands carry that query, never a
price or graph; FIFO revalidation and participant receipts govern confirmation.

First construction may publish a complete same-epoch snapshot changing an exact
terrain profile to its installed mixed railway profile, retaining map, packs and
provenance. The client accepts this specific handoff without reconnecting; other
profile changes still bootstrap. No durable schema or save version changes.

P4-11 adds `SlopeQuery` / `SlopePreview`, read-only
`POST /api/railway/slope/preview` and FIFO `editSlope` for the distinct
[Slope task](../doc/parity/parity-slope-tool.md). Query inputs contain only
expected epoch/geometry/content, selected position, cardinal climb and Lay/Remove;
prices and candidate IDs are authoritative outputs. Legal previews carry all eight
unique rail/filler/support/wall members, four ordered transition positions, elected
piers and explicit pier losses. Removal resolves any member to its owning base.
The existing role/participant/receipt and terrain-to-mixed promotion rules apply.
Save10/protocol8 mixed state and chunks retain every invisible occupied cell.

P4-18 extends the current mixed schema with `kind: stationary`, exact stationary
bindings and an optional `construction` cell payload (stage 0–4, ground 0–6,
door flag). The existing clock state carries one bound one-shot per unfinished
cell, preserving order and the world-local construction random stream. Completion
replaces the site owner and charges the source price; cancellation removes its
pending actions. `RailwayQuery.infrastructure: stationary` carries a bounded,
opaque `stationaryType` ID and identical point endpoints. Removal resolves the
actual owner independently of that selected ID. Existing Save10/protocol8 documents
without sites retain their shape. See [the lifecycle and contribution ledger](../doc/parity/parity-stationary-tool.md).

P4-19 adds optional `mixed.speedLimits` with ordered `low`, `medium`, `fast`
XYZ arrays (8,192 entries each). Empty membership is omitted. Restore validates
TrafficVoxel existence, preserving duplicate order and cross-list state. All
infrastructure replacement paths prune absent Traffic only. The shared railway
query adds `infrastructure: speed`, `speed: low|medium|fast`, `speedSlope` and
cardinal `speedClimb`; slope input endpoints agree. Preview and WebSocket commit
share role/revision/content/input validation. No booking or train movement is
introduced. See [authoring and P5 handoff](../doc/parity/parity-speed-limits.md).


## P5-05 fleet boundary

Current Save10/protocol8 add `mixed.fleet` and its required `mixed.queue` as an
atomic replacement component in snapshots and deltas. Arrays preserve train/car,
group-member, controller and location-keyed harbor order. Absent members encode
fleet removals together with references and Traffic occupancy. Scalar queue changes
can occur without a geometry revision. The save queue must exactly match `clock`.
`RailComponent.controllerId` is reserved-null for every signal (TRAIN-D010).

[`fleet-v11.json`](saves/fleet-v11.json), [snapshot](fixtures/snapshot-fleet.json)
and [delta](fixtures/delta-fleet.json) are literal data-only witnesses. The fleet
fixture requires a trusted dispatcher supplied to `SaveCodec.ReadWorld`; the
P5-08 movement implementation is not activated here. Unplaced inventory needs
no dispatcher. Unknown definitions/providers/actions or malformed graphs reject
before replacement. [Full contract and checks](../doc/parity/parity-fleet-transport.md).
Save8 is retired under [historical/save-v8](historical/save-v8/README.md);
protocol6 peers are rejected. Exact content hashes remain unchanged.

Normal railway build queries optionally include `via`, an ordered array of up to
eight intermediate positions (10 nodes including `from` and `to`). The server
validates the continuous, coplanar route including bends at intermediate nodes,
and previews and commits it as one atomic construction edit. Road build queries
accept the same `via`: the server snaps each leg to an east-west or north-south
line through the previous snapped node, allows straight continuation or a
90-degree turn at each node, snaps to the other axis where the dominant axis
would reverse onto the previous leg, and rejects a node exactly behind on the
previous line with `roadReversal`. Other
railway infrastructure and removal queries do not accept nonempty `via`.

Road build and removal queries optionally include `diagonal: true` (additive to
Protocol 20). Each leg then snaps to the nearest of eight directions. With `lo`
and `hi` the smaller and larger of `|dx|` and `|dy|` from the previous node, a leg
is straight where `12·lo < 5·hi`. Otherwise it is a staircase of
`(|dx| + |dy| + 1) / 2` steps along each axis, covering twice as many voxels plus
one, which begins along X unless that would reverse the previous step. A diagonal
straight back along a diagonal is refused with `roadReversal`. A diagonal build leg
over track is refused with `roadDiagonalTrack`, except for `railballast` styles.
Diagonal removal follows whichever of the two staircases between its ends has more
road, and clears only the connections along it.
[`road-legs.json`](../tests/fixtures/road-legs.json) lists the legs that server and
client must agree on.


Canonical manual driving was removed on 7 November 2026. Snapshot/Delta no longer
include `fleetControl`, and the canonical fleet controller kinds are Simple,
Delegation and Timetable. Save10 and wire schemas reject Manual fleet records.
The older acquire/release/setController/controllerInput contracts above remain
for the explicit prototype regression harness only; canonical sessions return
`operationUnavailable`. See [the removal decision](../doc/parity/parity-fleet-manual.md).


## P6-05 station boundary

Save10/protocol8 add optional `mixed.stationGraph`, with a required `mixed.queue`
even when no fleet exists. The full graph replaces atomically with geometry,
spatial owners, fleet, accounts and callbacks. Explicit buildings, platforms,
yards, outlooks, passages, passenger counters, three transport logs and timers
preserve qualified definitions and all array order. `listeners` retains each
provider's local station order; `listenerMemberships` separately retains ordered
station-side provider IDs. STATION-D003 permits asymmetric edges; loaders never
rediscover or repair them. Provider references resolve actual spatial owners.

P6-16 adds optional `listeners[].provider`: data-only population expressions,
land value, XY/height scale, special classification and `input: "controlled"`.
Absent metadata remains unbound and is omitted by writers. Expressions have
depth16/node256 bounds and checked source arithmetic. Metadata edits require
the provider owner's revision. The source fifth-station asymmetry remains;
removal clears dangling local IDs without rediscovery. Save10/protocol8 and
catalog identities are unchanged. [P7 handoff and evidence](../doc/parity/parity-station-demand.md).

Station callbacks use intervals60/1440, retain registration cookies and advance
FIFO order; construction/train callbacks remain one-shot. The duplicated save
queue must exactly match `clock`. Version7 peers and Save9 documents are rejected.
The shared [snapshot](fixtures/snapshot-stations.json) and
[save](saves/stations-v11.json) are literal transport witnesses, not constructed
station gameplay. [Implementation, reproduction and scope](../doc/parity/parity-station-transport.md).

## Platform construction queries

`ThinPlatformQuery` and `WidePlatformQuery` carry expected epoch, geometry
revision, minute and content version, Place/Remove, position, cardinal direction,
length1–100 and target platform ID/revision. Thin adds `roof`; wide adds
`secondLane`, with lane0 mandatory at creation. Preview endpoints are
`/api/station/platform/preview` and `/api/station/wide-platform/preview`.
`editThinPlatform` / `editWidePlatform` commit the echoed query and exact
`expectedCost` through the existing authority/receipt boundary. Previews are
read-only and validate transition admission; clock or geometry changes invalidate
the quote. Wide placement positions are ordered center, lane0, optional lane1.
Removal resolves the full platform from a center/yard cell and retains normal
track. Both use current Save10/protocol8 state; host/service and subsequent lane
editing retain their later P6 slices. See [wide-platform evidence](../doc/parity/parity-wide-platforms.md)
and [slim-platform evidence](../doc/parity/parity-thin-platforms.md).


## Platform properties and logical connections

`POST /api/station/platform/properties` echoes a `PlatformPropertiesQuery` with
expected epoch, geometry revision, content version and platform ID/revision. Its
`PlatformProperties` response lists authoritative `PlatformHostCandidate` rows:
direct ID/revision/location/type and resolved station ID/revision/location.
This authenticated read-only operation adds no state or sound event.

`editPlatformProperties` commits that query, independent `name`, exact qualified
`bell`, nullable `hostId`, `expectedHostRevision` and `expectedStationRevision`.
Null host requires zero host/root revisions. Commit revalidates candidate membership
and all fences through the existing command role/epoch/receipt boundary, then
publishes name, host, child disconnects, bell and matching spatial revisions
atomically. No-ops preserve state; property edits preserve accounts, queues and
RNG. Dirty browser drafts retain the query/candidate revisions until Reset.
Save10/protocol8 already retain these fields. Bell preview is local; departure
events remain P6-20. See [implementation and verification](../doc/parity/parity-platform-properties.md).

Wide-platform `addLane` / `removeLane` actions use the same preview and command
boundary. For these actions `secondLane` selects lane1 (left); false selects lane0
(right), relative to the platform heading. The position, direction and length are
the existing center geometry; platform identity/revision must be current. Legal
lane previews contain exactly that lane's ordered positions and cost zero. Commit
revalidates the epoch, geometry, minute, content, platform revision and occupancy.
Save10/protocol8 remain unchanged; slim platforms reject lane actions.


## P6-20 committed departure effects — protocol9

`departureBell` is live only: world/live epochs, committed publication sequence,
effect ordinal, train/platform IDs, selected bell definition and source location.
Join snapshots, replacements and resync snapshots include `effectsBaseline`;
there is no effect history in snapshots, receipts or Save10. State precedes events.
Clients discard old epochs, events at/before the baseline and duplicate ordered
identities. Reconnect obtains a new baseline. Local gesture/sound/visibility/
viewport controls cannot affect simulation. See [implementation and verification](../doc/parity/parity-departure-bells.md).

P6-23 adds `POST /api/station/information?protocolVersion=12&contentVersion=mixed-railway-content-1`.
The read-only `StationInformationQuery` carries expected world epoch, session
revision and absolute minute plus station/platform/train IDs. By default these
are exact fences. Optional `latest:true` instead accepts an earlier requested
revision/minute and captures the latest state in the same epoch; future fences
still reject. `observedRevision`/`observedMinute` identify the state used. Zero omits an
optional identity; at least a station or platform is required. A selected platform
must resolve to the requested station, or both its host and requested station must
be absent. Missing identities or stale fences return409, invalid input400,
unauthenticated callers401 and incompatible clients426. Any authenticated role,
including Observer, can query it.

`StationInformation` echoes the query and returns current demand, actual waiting
and source float32 daily boarding/alighting averages. These four fields are null
for a disconnected platform, distinct from a connected station with zero demand.
It also returns the required/current yard indices and a current-state diagnosis:
missing host/platform/train, unplaced/Outside head, wrong direction, index outside
platform, head away/wrong yard cell, arrival Pass, forwarding, wait or ordinary
departure. Controller evaluation uses the effective train/group instance and
resolved station location at the requested minute. It never commits a handler's
returned train, passenger exchange, timer, booking or bell. This is a current-call
check, not a prediction of a future departure. Clients abort/discard responses
when selected identities or epoch change. Exact queries additionally reject
revision/minute changes. The Information UI serializes live refreshes at most four
per second, labels the exact observed game time, and cancels old selection requests;
ordinary clock advancement cannot starve a live read on a delayed network. This additive HTTP
query changes neither protocol9 socket state nor Save10.

## P7-05 city boundary — Save11/protocol10

[`City`](schema.json) adds optional `mixed.city` format1 with explicit ownership,
producer provenance, construction callbacks, heat/settings/search/cache continuation
and both station listener directions. The current save schema is
[`save-v11.schema.json`](save-v11.schema.json); Save10 files/schema are retained
only under `historical/save-v10`. Current code rejects all older formats.
`POST /api/city/preview` reads a fenced structure/cancellation preview;
`cancelCityConstruction` uses the command FIFO, Owner/Operator authority and normal
receipts. Fixed/variable/half placement and heat now have their own delivered slices; automatic development remains later work.
See [contract and verification](../doc/parity/parity-city-transport.md).


## P7-11 half-voxel construction

`POST /api/city/fixed/preview` and `editFixedCity` retain the shared city
construction API. `FixedCityQuery.half` optionally carries `{side, direction, color}`:
`side` is `back` or `fore`, `direction` is 0/2/4/6, and color must be available in
the actual definition. Half placement requires this selector and omits `height`;
fixed/variable requests reject it. Half removal with a selector removes that side;
omitting it removes the whole shared owner. Quotes contain exactly one occupied
voxel, initial creation cost, free compatible addition/partial removal, or the
¥300,000 last/whole-owner demolition fee. Shared half payloads participate in quote
review; stale shared content cannot be confirmed solely because price and owner
identity remain equal. Existing role/epoch/content/time/receipt checks apply.
Save11/protocol10/City1 are unchanged; existing half state persists both present
halves and initial producer/subsidiary provenance. See
[implementation and focused evidence](../doc/parity/parity-half-city.md).

## Account journal

The source keeps only cash and fixed-size per-genre `TransactionHistory` totals
(today, this month, this year, yesterday, last month, last fiscal year and the
31-day/12-month windows). The port keeps one `AccountTransaction` per source
spend/earn call, but a committed state retains only the newest 8,192 entries.
Older entries fold into the optional `accounts.baseline`: cumulative rescue count,
the last folded entry (its cash, sequence and ordering context) and the four genre
recorders as of that entry's minute. Readers replay the retained entries from the
baseline, or from `initialCash` when it is absent. Writers omit an absent baseline,
so worlds that never exceeded 8,192 entries keep their exact Save 11 bytes.

A successor either reuses its predecessor's baseline or ends it at an entry the
predecessor retained. Entries both retain must match by sequence. One operation may
book at most 8,192 entries (`accountCapacityLimit`); a full journal never blocks
construction or the clock. A save with a baseline is rejected by servers that
predate it, so roll back only to a pre-baseline backup.

Since P8-08, readers do not replay entries with the single current
`bankruptcyIncrement`. An entry with `topUps > 0` was rescued by
`(cashAfter − (cashBefore − expenditure + revenue)) / topUps`. That value must be
an exact positive integer, either the current setting or one of the three
offers, with `0 ≤ cashAfter <` that increment. An entry without rescues must
leave a nonnegative remainder equal to `cashAfter`. Earlier rescues therefore
reopen exactly after an Owner change.

## Bankruptcy settings

`configureBankruptcy` sets the rescue increment as one world rule.
`expectedIncrement` must equal the current value, or the command is rejected
with `staleRevision`. Only the Owner applies; Operators and Observers receive
`notAuthorized`. Any value other than the three offers returns `invalidInput`
and changes nothing. The current value is an accepted no-op. A change keeps
the journal, cash, clock, queue and random streams and affects only later
bookings. The show-message flag is client-local and never sent.


## Development settings

`configureCitySettings` applies the eleven registered DevelopConfigure values as
one world rule. `expected` must equal the world's current values exactly (the
defaults when its city is not yet active); a different value rejects as
`staleRevision`. Only the Owner applies; Operator receives `notAuthorized`.
All values are JSON numbers. The server admits `updateFrequencyHours` as a
positive Int32 integer, `alpha`, `diffusion` and `bareConductivity` within
float32, a positive `maximumPricePower` with a finite reciprocal and
nonnegative `populationPower`/`landValuePower`. It then evaluates the candidate
against the current land values, next diffusion pass, price window, replacement
threshold, pickPlace bounds and station strengths. A refused candidate returns
`invalidInput` with `reason` and comma-separated `fields` arguments and changes
nothing. Identical values are an accepted no-op. Applying changes no timer: the
diffusion callback keeps its captured interval and later deposits use the new
cadence. An inactive city activates first with the default 600-minute timer.
Local Save/Load presets never reach the server. See
[development settings](../doc/parity/parity-development-settings.md).
