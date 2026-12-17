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

## P10-14 chapter review

The 17 December 2026 review checked all eight EN/JA chapter pairs against
the delivered browser workflows and examined where each could lead players
to expect a different result after import or restore.

| Chapter | Review against delivered behavior |
| --- | --- |
| Interface and controls | Checked menu access, mouse and touch review gestures, shared clock authority and local display/audio preferences. The Help journey exercises keyboard navigation and focus return. [Menu delivery](web-parity-workflow-menus.md) |
| Worlds and terrain | Checked Owner confirmation for world replacement, the link to backups and the distinction between editing the ground and changing the height cut. [Map view delivery](web-parity-workflow-map-view.md) |
| Railway construction | Checked route, crossing and equipment guidance for installed definitions. Import guidance explains that rails are retained and an omitted signal leaves ordinary track. [Import cascade](web-parity-legacy-import-cascade.md) |
| Stations and passengers | Checked platform connections, catchment and stop diagnostics. The import report covers affected stations, platform links, bells and dependent entries. [Station delivery](web-parity-station-delivery.md), [import report](web-parity-legacy-import-report.md) |
| Trains and timetables | Checked placement, controllers, groups and rule files against the fleet workflow. The import section covers missing vehicle definitions and points readers to the continuation notes. [Train player guide](web-parity-fleet-manual.md), [import conversion](web-parity-legacy-import-conversion.md) |
| City and economy | Checked the saved city-growth switch, parked cars, finance and stadium guidance. The import chapter explains omission and the difference between importing a legacy world and restoring a saved Online world. [City acceptance](web-parity-p7-acceptance.md), [economy acceptance](web-parity-p8-acceptance.md) |
| Saves and multiplayer | Documents server slots, file upload and drop, confirmed replacement, ExAV formats and report sections, Save 15 changed-content checks, reconnect and checkpoint recovery. [Save compatibility guide](web-save-content-compatibility.md), [deployment recovery](web-deployment.md#restore-and-rollback) |
| Troubleshooting and glossary | Explains how to locate a browser's missing-picture or sound diagnostics and which report details to copy when asking for help. [P10-10 browser coverage](../web/tests/browser/content-diagnostics.spec.ts) |

The stand-alone check covers all sixteen chapter URLs at 1280 and 360 px,
chapter and section targets, keyboard access, and retaining the current
section when switching languages. The four iframe checks cover both
languages at both widths, all chapter links, contextual help, the active
section in the new-tab link, Escape, Close and focus return. They also
compare the camera and exact paused session state before and after the
dialog. [Focused manual browser cases](../web/tests/browser/manual.spec.ts)

The local verification passed 93 selected C# tests and ten Chromium cases.
The browser selection included ExAV import, the 0.4 city crash-and-restore
journey, Save 15 rebinding and the missing-picture fallback. The local
browser summary is `tmp/p10-14-browser/summary.json`.
