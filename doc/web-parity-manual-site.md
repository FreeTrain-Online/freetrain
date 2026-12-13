# P9-HELP manual site delivery

**13 December 2026.** The player manual is an independent Vite/Svelte build in
`web/manual/`. Its artifact is `web/manual/dist/`, with direct English and
Japanese HTML chapter paths. The game artifact in `web/dist/` contains only the
iframe dialog and a configurable site URL. `web/manual/README.md` documents the
small component set, local build, Pages workflow and base-path setting.

## Content review

The manual describes tasks and outcomes rather than fixed panel layouts. Its
header uses the FreeTrain Online SVG logo. The owner-provided annotated map
image shows a track route; two literal browser gameplay crops show terrain
raising and platform placement. The historical Word UI captures and drawn
action diagrams are not used. A
text-based station connection diagram explains the passenger service sequence.
Section IDs and EN/JA chapter IDs match, so language switching preserves a
section link.

| Manual screenshot | Browser evidence source | Crop (width × height + x + y) |
| --- | --- | --- |
| `raise-terrain.png` | `tmp/p3-17/canonical-output/paint-terrain-holding-left-560e5-ower-reduces-surface-height-canonical/paint-en.png` | `230×155+370+355` |
| `track-route-preview.png` | Owner-provided annotated game-map screenshot | Full image, `862×490` |
| `platform-preview.png` | `tmp/p6-15-browser-verified/platform-en-4-preview.png` | `340×175+570+385` |

| Chapter | Current workflow and historical evidence used |
| --- | --- |
| Interface and controls | P9-03–09/14–17; historical Word toolbar/menu and later online manual `MAN-T*`, `MAN-M02`, `MAN-O01/03` |
| Worlds and terrain | P3, P7 land work, P9-06; `MAN-M01/05`, `MAN-O02/05/06` |
| Railway construction | P4/P7 roads and P9-10/12; `MAN-W01/02`, `MAN-O04/11/16`, ExAV railway/road FAQ |
| Stations and passengers | P6 and P9-12; `MAN-W03–06`, `MAN-O07`, ExAV station/operation FAQ |
| Trains and timetables | P5 and P9-07; `MAN-W07–09`, `MAN-O08/09`, ExAV train FAQ |
| City and economy | P7/P8, P9-10/13; ExAV building/economy FAQ |
| Saves and multiplayer | P2 saves, P9-13/17 and current P10 boundary; `MAN-A21`, `MAN-E13/14`, `MAN-O10/14` |
| Troubleshooting and glossary | P9-08/13/15; `MAN-O10/12/15`, ExAV FAQ/glossary |

The [historical manual review](web-parity-manual.md) and [later online-manual
comparison](web-parity-online-manual.md) are comparison evidence. The ExAV
source review and delivered browser workflows control current descriptions.
Windows installation, DLL, legacy crash and excluded-feature instructions were
removed. The site names FreeTrain, FreeTrainEx, FreeTrainEx-Av and FreeTrain
Online contributors; the game's About/Credits/License retain detailed notices.

## Browser and build evidence

- `deno task build`: clean app checks and two separate Vite outputs; 17 manual
  HTML entry points, eight chapter pages in each language and the root redirect.
- Stand-alone Chromium pass: all 16 direct chapter URLs at 360 px, language and
  section links, no horizontal overflow or page errors. Desktop English and a
  340 px iframe with Japanese chapter navigation also passed.
- `web/tests/browser/manual.spec.ts`: focused canonical Chromium pass with a
  real game backend and the built site served at the planned Pages origin. It
  covers the EN dialog, contextual New world deep link, current-page new-tab
  link, Escape, Close, focus return, all eight narrow JA chapters, camera and
  exact paused world state. Latest result:
  `tmp/browser-run-6ZHY62/summary.json` (1 passed).

## P10 boundary

P10 historical import and additional recovery paths are still pending. The
current save chapter explains the delivered format/rules/content rejection and
atomic world replacement without promising the P10 importer. P9-HELP-05 remains
open for a content refresh and acceptance pass after P10 behavior is delivered.
