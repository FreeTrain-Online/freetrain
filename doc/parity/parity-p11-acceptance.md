# P11 acceptance: ready for a hosted, invited-only server

**Closed, 26 December 2026.** The owner accepted the known limitations below and has
deployed the development (`dev`) version to the cloud. A `stable` image and performance
improvements are goals for after parity.

**Scope, owner decisions of 25 December 2026:** P11 exits when the game is ready to deploy
to Google Cloud. Only invited people with access keys play. The operator sets the largest
map, so that 8, 4 and 2 GB servers are possible, and may limit forest to save memory.
The deployment follows the [Google Cloud runbook](../developer/deployment.md#google-cloud-deployment).
Formats: Save 16, protocol 20.

## Exit criteria

| Criterion | Evidence | State |
| --- | --- | --- |
| Release gate | Every step of `check-web-prototype.sh`: 3,332 C# tests, 361 Python tests (one skipped), 783 client tests, both web builds. Browser smoke 16/16, and all 49 terrain, new-world and localization cases | Met. CI passes at `247b06ff` (26 December) |
| Release image | amd64 and arm64 build from pinned bases. The content check compares all 429 served files with the catalog, finds 45 plugins and no optional pack. CI now builds and checks the image | Met |
| Deployment | `test:deployment` on the amd64 Compose stack: HTTPS/WSS, cookies, origin and version checks, SIGKILL recovery, clean stop, unusable checkpoint replaced, oversized checkpoint kept, strangers refused, `backup.sh` archive restored into an empty volume | Met; repeated on 26 December on the image published for `247b06ff` |
| Server sizes | [Server sizes](../developer/deployment.md#server-sizes), measured in memory-limited containers | Met |
| Exposure review | See below | Met |
| Long play and recovery | See below | Met |
| Operations | Runbook, invited players, backups, monitoring, upgrade and rollback | Met: the owner has deployed the `dev` version |
| Optional packs | The release image starts without packs, and with AdditionalPluginSet mounted as a [compiled pack image](../developer/deployment.md#optional-packs); all 12,439 served files match their catalogs (with MelodySet also mounted, for local use only). Backup and clean stop work with packs mounted | Met |

## Long play and recovery

Release image, 3200 MB, two CPUs, four connected clients that reconnect in turn, fastest speed.

| City | Played | Command reply p50 / p95 / longest | Memory while running | Clients dropped, failed checkpoints |
| --- | --- | --- | --- | --- |
| Medium mixed city (developer scenario) | 66 game days in 20 min | 54 / 186 / 761 ms | 377–490 MB | none |
| Imported 1500 × 1090 ExAV city | 377 game days in 57 min, across a fiscal year change | 47 / 60 / 104 ms | 257–468 MB, no upward trend | none |

Each city was created on the previous release (`3940e721`), stopped, and opened by the new
one; later killed with SIGKILL after a checkpoint, and stopped and started once more. The
downloaded world was identical every time. With the clock paused, 40 station renames on the
1500 × 1090 city took 51 / 151 / 164 ms and none was rejected. The host was an Apple
Silicon laptop running the arm64 image; a shared-core cloud VM will be slower.

## Exposure review

- Every game, save and world-changing endpoint refuses a visitor without a key. Public by
  design: the static client, the content catalog, map limits, forest and heightmap choices,
  and `/health`.
- Sign-in: ten attempts a minute per address (IPv6 per /64) instead of one shared counter
  that a stranger could exhaust for everybody. The published example keys are refused.
- Cookies are Secure, HttpOnly and SameSite=Strict; foreign origins get 403. The proxy adds
  `nosniff`, `X-Frame-Options: SAMEORIGIN` and a referrer policy.
- Uploads and new worlds are limited to the Owner, by size and by the server's map limit.
  Anonymous event streams are capped at 128.
- Dependencies: .NET 10.0.13 → 10.0.16 (three security releases), Caddy 2.11.2 → 2.11.9,
  Vite 8.3.4 → 8.3.8, fast-uri 3.1.8 → 3.1.9. Afterwards no pending Ubuntu security
  updates in the image, and no known vulnerability in the NuGet or client packages. No
  image scanner was used.
- The container has a read-only root, no capabilities, an unprivileged user and rotated logs.

## Findings

| Id | Finding | Result |
| --- | --- | --- |
| F001 | CI at `3940e721`: two C# tests failed with "connection reset by peer" | Not reproduced: these tests pass in every local gate run and with a single processor. Cause unknown. Not seen again in the CI runs up to `247b06ff` |
| F002 | 512 MB container limit | Fixed: 3200 MB default and tested server sizes |
| F003 | One sign-in counter for everybody | Fixed |
| F004, F005 | Deployment check outdated; CI never built the image | Fixed |
| F006 | Guides named removed commands | Fixed |
| F007 | The capacity probe lost its command line in the attic cleanup | Fixed by restoring [TerrainTransportProbe](../../tools/TerrainTransportProbe/Program.cs) |
| F008 | Stopping the server with a browser tab open killed it before the last save | Fixed, with a regression test |
| F009 | Old compiled versions of optional packs were never deleted (19 GB) | Fixed, with a regression test |
| F010 | Outdated runtime and packages | Fixed |
| F011 | No way to configure invited players in the shipped stack | Fixed: `deploy/players.env` |
| F012 | AdditionalPluginSet cannot be compiled in a 3200 MB container; compiling needs about 3.2 GB | Fixed: `build-pack-image.sh` ships it compiled. It then starts in 8 s with a 0.9 GB peak, also at 1400 MB |
| F013 | A server without a checkpoint could stop at startup: about one random seed in a thousand (3 of 2,500 at the default size, all coasts) has no valid map. Seen once in CI, at `fd260cdb` | Fixed, with a regression test: another random seed is tried, up to ten. A configured seed is never replaced |
| F014 | The deployment check failed once the map had a second canvas for WebGL2 | Fixed |

## Capacity findings carried from earlier phases

The owner accepted all of these as known limitations on 26 December 2026. None stops an
invited-only server with cities like the ones above. Improving them is future work.

| Finding | Disposition |
| --- | --- |
| P4-CAP-001/002, FLEET-CAP-002, STATION-CAP-002 (slow feedback in dense scenes) | Known limitation of the measured extreme scenes, not rerun. Replies in the played cities are given above |
| FLEET-CAP-001, STATION-CAP-001/004 (128 trains or 128 stations run below nominal speed; a pause can go unanswered for 15 s) | Known limitation from the earlier browser measurements. No fresh browser capacity run was made |
| CITY-CAP-002, CITY-CAP-BUDGET, browser city capacity | Known limitation: 8,192 city owners per world |
| ECON-CAP-001..003 (busy minutes at or over 400 ms) | Known limitation. The longest reply in 66 days of the medium city was 761 ms |
| ECON-CAP-004 and the unmeasured items | A year of growth is now measured: 377 days of the imported city took the save from 4.9 to 6.6 MB. The 8,192-instrument medium city, bulk subsidiary purchases and crowded game days remain unmeasured |
| `stocks` resent every three game hours | Kept: normal play used 5–9 kB/s per client |
| 1500 × 1090 × 45 map limit | Kept. No increase: the largest map already decides the server's memory |

## Changes after the acceptance runs

The long play, server sizes and exposure review were measured on 25 December. WebGL2 map
drawing, hard bankruptcy, the log out button and `deploy/deploy.sh` came afterwards. They
were checked on 26 December with CI, the Python checks of the release gate, the
deployment check and their own browser tests. The long play was not repeated.

## Handed on

- **Owner:** the [go-live checklist](../developer/deployment.md#7-go-live-checklist) of the running server.
- **Future, after post-parity improvements:** the first `stable` image. Until then servers
  use the `dev` channel.
- **Future:** performance and capacity improvements, starting from the table above.
- **UX3:** real devices, input methods and browsers other than Chromium.
- **POST-BRANDS, POST-ASSETS, POST-HASHES, POST-SAVES:** unchanged. Real brand names are
  still in the bundled content; settle POST-BRANDS before opening the server to the public.
- **After POST-SAVES:** upgrades across save formats. Until then a release that changes the
  format cannot open older saves.
