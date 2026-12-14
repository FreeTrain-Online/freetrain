# P9-01 workflow/action-map contract — 7 December 2026

**Complete at source-specification scope.** The reviewed authority is stable ExAV
2.1.1.12/V2, Git `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, SVN r115, `trunk/`.
This slice changes no production code, save format, protocol, content identity
or shipped EN/JA text. P9-02 owns independent fixtures; P9-03 onward owns the
workflows. P9 phase acceptance remains open.

The [workflow review](parity/workflow-review.json) is generated from the
[workflow rules](parity/workflow-rules.json), which hold every hand decision, by
`scripts/review-workflows.py`:

```sh
python3 scripts/review-workflows.py --check                    # regenerate and compare
python3 scripts/review-workflows.py --check --source-root ../freetrain-exav-archive
python3 scripts/review-workflows.py --write                    # after editing the rules
python3 -m unittest scripts/tests/test_workflow_review.py
```

`--source-root` checks these against the original Git blobs, never a working tree:
- every planning-observation excerpt;
- the sha256 of all 166 action source files;
- four whole-tree absence claims.

Once the review is committed, its inputs are read as of the commit that added it.
Later P9 edits to the delivery records or the manual documents therefore don't
change this record. Only the rules and the generated review are read live.

## Join and denominators

Every one of these is joined to an existing runtime binding, a P9 step or a
recorded disposition:
- 1,406 source actions, 87 workflows, 46 consumer routes and 15 EXAV-ACTION findings from the [action review](parity/exav-action-review.json);
- 145 MAN/DEV rows (89 MAN, 56 DEV);
- 3,671 text candidates.

The joins work as follows:
- **Station, city and economy:** their delivery overlays bind actions by id. A row
  whose overlay owner names P9 stays P9 work. These are the 34 economy
  `options-boundary` controls, the 42 city catalog controls and the 37
  road-extension controls.
- **Railway, train and terrain:** these bind by source file. A "delivered" rule
  must name the review whose `sourceReviews` contains the action's file; the
  generator refuses it otherwise.
- **Domain event surfaces** under `framework` (clock handlers, click hooks and
  listeners) are infrastructure owned by the review that lists their file.

| Action disposition | Count |
| --- | ---: |
| Delivered by an earlier slice | 843 |
| Infrastructure bound through its owning review or consumer | 151 |
| **P9 residue** (no runtime binding) | **178** |
| **P9 closure** (earlier runtime, P9 finishes it) | **149** |
| P9 adaptation record (layout/docking) | 9 |
| Later phase (P10: MRU, file drop, window state) | 12 |
| Deferred BGM / excluded (debug window, external music) / stretch weather | 4 / 7 / 1 |
| Source-only, supporting code, P0 reference scopes | 52 |

No rule may match nothing, and no in-scope action may be left without a rule or a
non-P9 overlay binding.

### Step denominators

| Step | Residue | Closure | What it covers |
| --- | ---: | ---: | --- |
| P9-03 | 87 (+9 adaptations) | — | Main menu, toolbar, dynamic special-rail/road/structure items, command execution, docking/layout adaptations |
| P9-04 | 24 | — | Clock menu speeds, toolbar timer, status clock |
| P9-05 | 7 | 9 | Day/night toolbar group and preview redraw on an appearance change |
| P9-06 | 12 | 6 | Height cut (menu, window, wheel), pan modifiers, bounding boxes, hidden trees |
| P9-07 | 7 | 27 | Train tracking/information (P5-25 runtime), View → Map, minimap |
| P9-08 | 7 | 7 | Message style and time, error details, status/progress messages |
| P9-09 | 10 | — | Sound-effect switch and repeatable-effect limits |
| P9-10 | — | 37 | Generic catalog controls, and the 11 selector families below |
| P9-11 | — | 5 | Category tree |
| P9-12 | — | 42 | Road-extension menus, station list, station/platform click inspectors |
| P9-13 | 21 | 1 | About, Credits/License links, installed plugins, surface-allocation disposition |
| P9-14 | — | 15 | Remaining `ConfigDialog` options |
| P9-HELP | 3 | — | Help menu and online help |

P9-10's selector families still use plain dropdowns:
- electric poles;
- special rails;
- speed limits;
- platforms;
- passages/stairs;
- roads;
- ground cover;
- fences;
- half-voxel choices;
- special structures;
- train purchase.

The shared catalog already serves city, signal, stationary and station.

Of the text candidates:
- 2,408 are reviewed by the P3–P8 slice localization records.
- 454 keep their P0 reference/exclusion scopes.
- 809 are P9-15 residue. Each carries its consuming step where one exists
  (P9-13 133, P9-06 22, P9-03 19, P9-08 18, P9-12 16, P9-05 2, P9-09 2).

Of the 145 MAN/DEV rows:
- 88 are closed by existing slice records or a named owner.
- 43 are P9 residue with named steps.
- 14 are historical context, authoring reference, proposals without gameplay
  credit, or deferred BGM.

## Decisions

| Id | Topic | Status | Disposition |
| --- | --- | --- | --- |
| P9-D001 | Weather | Owner (OWNER-WEATHER-2026-12-06) | Stretch goal STRETCH-WEATHER. ExAV's overlay is commented out and its picture was never shipped. |
| P9-D002 | Overview map | Owner (OWNER-MINIMAP-2026-12-06) | Embedded, collapsible minimap in P9-07. It shows terrain, water, rails, roads, stations, buildings and the viewport; click, tap or keyboard centres the view. There is no full-screen overview. |
| P9-D003 | Day/night and season | Owner (OWNER-APPEARANCE-2026-12-06) | Local View choices: Follow clock / Always day / Always night, and Follow calendar / Always spring / summer / autumn / winter. Persisted in `localStorage`; not world state. |
| P9-D004 | Fast clock | Owner, empirical gate | Owner-only shared Fastest preset, 8× as the goal. P9-04 measures it, may reduce publication frequency, and may settle slower. Panels never pause shared time. |
| P9-D005 | Messages | Retain source | `showErrorMessageBox` / `messageDisplayTime` become one local preference: timed (3 s) or persistent. |
| P9-D006 | Surface allocation, VRAM | Plan adaptation (MAN-M07) | Native-only. About shows build, protocol, save and catalog identity instead. |
| P9-D007 | Multiple map windows | Owner | One map view per page. Ctrl+M focuses it (View → Map removed, P9-03-A14); the height-cut window becomes the map navigation height-cut button and its slider. |
| P9-D008 | Wheel and height cut | Owner | Plain wheel zooms/pans; Shift+wheel steps the cut; Alt/Option with `-` / `+` / `=` steps it from the keyboard (typed character or physical key), pairing with the plain `-`/`+`/`=` zoom. Ctrl/Cmd stays browser page zoom. |
| P9-D009 | Bounding boxes, hidden trees | Retain source | Local View options, defaults off. The bounding-box (drawing range) option was later removed by owner direction (14 December, P9-06-A07). |
| P9-D010 | Sound effects | Retain source + browser-audio policy | Local, default on. Source repeat limits; play only where the event is visible locally; own purchase/placement only; gesture-gated. |
| P9-D011 | Online help | Owner (OWNER-MANUAL-SITE-2026-12-06) | Manual site in an iframe dialog. |
| P9-D012 | Docking/toolbar customizing | Plan adaptation | Browser layout and registry destinations. |
| P9-D013 | MRU, file drop, window state | Plan adaptation | P10. |
| P9-D014 | Preview-world view | Retain source | Source-only; no consumer. |
| P9-D015 | Music | Owner (OWNER-AUDIO-2026-10-27) | BGM deferred; A4/user files excluded. |
| P9-D016 | Season art switch time | Retain source | Art reloads at the 06:00/18:00 repaint; P9-02 pins it. |
| P9-D017 | Status-bar error cue | Owner (OWNER-ERROR-CUE-2026-12-07, P9-Q008) | Silent in both presentations; the error icon and a screen-reader announcement carry the cue. ExAV's `MessageBeep(MB_ICONHAND)` is an OS sound that ignores the effect switch. Added 7 December from P9-02. |
| P9-D018 | Bank and securities menu icons | Owner (OWNER-MENU-ICONS-2026-12-07) | P9-03 tries the unused source bitmaps `bank_icon.bmp` / `SEC_icon.bmp` beside Bank and Securities as a port addition; kept if they look right, otherwise recorded why not. Added 7 December from P9-02 (P9-F012). |

### ExAV comparisons behind the owner decisions

- **Clock.** ExAV's menu speeds are timer intervals of 200, 100 and 50 ms. Each
  tick advances two minutes, giving 100/50/25 ms per game minute, which is the
  port's 0.5×/1×/2×. Fastest uses a 1 ms interval and loops two minutes per
  iteration while the window can take focus (`MainWindow.timerHandler`).
  `Clock.tick` also returns while any construction controller is active, which
  is a single-player pause. The port runs 0.125×–2× on a shared clock, capped at
  4 minutes per 50 ms pump. An earlier port fastest mode was removed because
  publication could not keep up.
- **Appearance.** `GlobalViewOptions.nightSpriteMode` (AlignClock default) is a
  `[Serializable]` `World` field. Day is `6 <= hour < 18`, and the season is
  `((month+9)%12)/3`, so winter is December–February. Art reloads only on the
  06:00/18:00 `PictureManager.reset`. ExAV has no season override. The port's
  former Night switch never followed the clock.
- **Wheel.** `MapView.OnMouseWheel` steps the cut on every plain wheel turn
  without checking Shift. The manual documents Shift+wheel, and ExAV has no zoom.
  Worlds have up to 64 levels (`WorldCreation.MaxLevels`), so digit keys cannot
  address every level.
- **Sound.** `RepeatableSoundEffectImpl.play` returns unless
  `MapView.isVisibleInAny(loc)`. Construction allows 5 concurrent plays at
  200 ms; `train.wav` allows 1 at 300 ms on every train move. Placement/removal
  plays `vehiclePurchase.wav` asynchronously, and purchase plays it
  synchronously.

### Findings

- **P9-F001:** the checklist's planning note (3 concurrent at 200 ms) quoted the
  unused default constructor. The real limits are construction 5/200 and train
  movement 1/300.
- **P9-F002:** the fast-mode status refresh `(i%60*24)==0` fires every 60
  iterations, by operator precedence. It is presentation-only.
- **P9-F003:** ExAV pauses the clock for active controllers and modal dialogs.
  The port adapts this: shared time never pauses for a panel or tool.
- **P9-F004:** the wheel ignores the documented Shift (the existing action finding).
- **P9-F005:** MAN-F01–07 is cited by the P5 records but never defined, so it
  is outside the MAN denominator.

### Owner questions

P9-Q001–Q007 were answered on 6–7 December; the review records the answers. None
is open. P9-Q007 chose Alt/Option with `-` / `+` / `=` for the height-cut step
keys, rather than Ctrl, which is the browser page zoom on Windows and Linux.

P9-02 raised P9-Q008 (the status-bar error beep) in its [fixtures](web-parity-workflow-fixtures.md);
the owner answered it on 7 December as P9-D017 (silent). The same day the owner
directed the bank/securities icon experiment as P9-D018. Both were added to the
rules and the review was regenerated; the action, row and text joins are unchanged.

## Planning observations pinned

P9-OBS-001–008 pin 42 excerpts with ledger sha256 and Git blob ids:
- weather;
- the preview map;
- clock speeds;
- global options;
- night/season;
- effect sounds;
- the map wheel;
- About VRAM.

The whole-tree absence evidence:
- no `new WeatherOverlayImpl(`;
- no `new PreviewMapWindow(` or `new PreviewForm(`;
- `IPreviewWorldBuilder` appears only in its declaration and its two
  implementers' class headers.
