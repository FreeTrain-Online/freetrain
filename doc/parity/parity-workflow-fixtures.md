# P9-02 independent workflow behavior fixtures — 7 December 2026

The [literal fixture set](workflow-fixtures.json) supplies **141 cases in 12
families**, derived from **53 pinned files** of stable ExAV 2.1.1.12/V2, Git
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, `trunk/`. It consumes the
[P9-01 contract](parity-workflows.md) and its decisions as written. Scope is
independent source specification only. This slice changes no production code,
save format, protocol, content identity or shipped EN/JA text. P9-03 onward owns
the workflows.

Expectations are literals written separately from production and from the port.
A one-time worksheet transcribed the tables by hand and stepped the traces minute
by minute. The [read-only oracle](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/workflow-fixtures.py) re-derives every
case in a different way:
- **Excerpt interpretation:** it reads the **82 pinned source excerpts (2,631
  lines)** stored in the fixture. Timer intervals, tick counts, the fast-mode
  predicate, day/night bounds, the season formula, the status format string,
  option defaults, message timing, repeat limits, construction hours, wheel and
  drag rules, designer menus, command bindings and plugin menu merges are all
  parsed, not hard-coded.
- **Closed forms:** traces and queues are recomputed in closed form rather than
  stepped.
- **Admissible orders:** it simulates every plugin order the loader admits.

The oracle imports no production, client or content code. It writes nothing and
generates no expectations.

Ordinary checking uses repository evidence only. Once committed, the inputs are
read as of the commit that added the fixture. `--source-root` also does two
things against the original Git objects:
- re-reads every excerpt;
- re-checks eight whole-tree claims over `core/` and `plugins/`:
  - the callers of `PictureManager.reset`, `MessageBeep`, the wave players and
    `RepeatableSoundEffectImpl`;
  - the only `Shortcut` assignments;
  - no code loading `bank_icon`/`SEC_icon`;
  - the `statusBar.Text` writers;
  - no keyboard handler in the map view.

Nine .NET Framework defaults the designer relies on by omission are recorded and
pinned. Examples are the Timer's 100 ms interval and the TrackBar's maximum of 10.

| Family | Cases | What it pins | Consumer |
| --- | ---: | --- | --- |
| Clock menu | 9 | Stop/Slow/Normal/Fast/Fastest = 9999 (stopped)/200/100/50/1 ms, two minutes per tick, so 0.5×/1×/2× and CPU-bound. Startup at the 100 ms default (Normal). Checked items and toolbar state. | P9-04 |
| Fast mode | 6 | Two ticks per loop iteration while the window can focus. Status refresh on `(i%60*24)==0`, every 60 iterations (P9-F002). Controller and modal pauses (P9-F003). | P9-04 |
| Status clock | 5 | `1年4月1日(土)  8時00分`: right-aligned hour, minutes in 10-minute steps, weekday from day 0 = Sunday. | P9-04 |
| Appearance state | 10 | Day is 06:00–17:59. Season `((month+9)%12)/3`, winter December–February. `useNightView` for AlignClock/AlwaysDay/AlwaysNight. Local plan modes. | P9-05 |
| Appearance switch | 6 | Repaints at exactly 06:00/18:00, on world creation and on a mode change. New-season art appears at the 06:00 repaint of day 1, while a picture first drawn earlier loads at once (P9-F016). | P9-05 |
| Options | 20 | Every `GlobalOptions` default, its controls and its application/world persistence. Message time 1–10 (default 3). Native surface allocation ForceSystemMem. Plan scope per P9-D003/D005/D006/D009/D010. Out-of-range stored time (P9-F014). | P9-05/06/08/09/13/14 |
| Messages | 9 | Status message clears on the first 500 ms tick strictly after N s, i.e. within (N, N+0.5] s. Box versus status routing, `MessageBeep(MB_ICONHAND)` ungated. Timed/persistent plan, silent in both (P9-D017). | P9-08 |
| Repeatable effects | 7 | Construction 5/200, train 1/300, departure bell default 3/200. Visibility gate. Front-only pruning of finished plays. Lead times 0, 200, 400… ms. Effects off consumes the queue silently. | P9-09 |
| Effect triggers | 24 | Construction step (weekday 09:00–17:59, not on decoration), train move with head inside, placement/removal (async) only on success, purchase (sync, before the spend). Effect menu items save immediately and are disabled without DirectAudio. | P9-09 |
| Height cut | 20 | Labels なし/地表/±n. Inclusive 0..cut draw loop and `heightCutDiff`. Underground chip. Top-down picking. Unmodified wheel (Delta<0 raises). Vertical slider. Shift+wheel and Alt/Option `-`/`+`/`=` plan (P9-D008). | P9-06 |
| Pan | 11 | Truncated distance >5 px for every button (P9-F009). Ctrl ×2, Shift ×2, both ×4, sampled at press. Click suppressed after a pan. Margin shift corrected (P9-F008). | P9-06 |
| Menus (MAN-A01) | 14 | Static menu tree, toolbar and view toolbar, clock drop-down, shortcuts (Ctrl+Q, Ctrl+M only), toolbar-to-menu equivalence, all 29 contributed items, admissible Rail orders, View/Construction/Road groups, mnemonic collisions, status bar, map-window menu merge. | P9-03/07/13/HELP |

Case classes: **100 source results**, **11 source-and-correction pairs** and **30
plan adaptations**. Corrected and adapted outputs always sit beside the source
output and never replace it.

## Corrections (obvious defects under ECON-POLICY-001)

| Finding | Source output | Adapted output | Fixtures |
| --- | --- | --- | --- |
| P9-F006 | After menu Stop, the toolbar Time button resumes at the 9,999 ms sentinel (about 0.01×), with no speed checked | Resume at the last chosen rate | `clock-toggle-after-stop` |
| P9-F008 | Each successful drag also shifts 16 px left and 8 px up: it reads the raw scroll position but writes through the margin-adjusted setter | Pointer distance × modifier factor only | eight `pan-*` cases |
| P9-F014 | A stored message time outside 1..10 makes the Options dialog throw | Falls back to the default 3 | `opt-display-time-zero`, `opt-display-time-eleven` |

Each implementing slice adds a code comment at the adapted site naming the discrepancy.

## Findings

- **P9-F007** corrects the wording of P9-F001. The 3/200 default constructor is
  not unused: departure bells construct it. Bells were delivered by P6-20 with
  3/200; construction 5/200 and train 1/300 stand.
- **P9-F009:** the non-left-button pan exemption tests the map view (never null)
  rather than the active tool, so every button needs the 5 px threshold. Retained.
- **P9-F010:** `ShowPanels` is true. The one-line descriptions that menu items
  write to `statusBar.Text` are therefore never visible.
- **P9-F011:** plugins load in `Set.getOne` order over an identity-hashed table.
  Only the system plugin is first. The fixed-index inserts give two admissible
  Rail menus:
  - Signal, Speed limit, separator;
  - Signal, separator, Speed limit.

  The garage can come before or after the three rail-plugin special rails. View
  and Construction have unordered plugin groups. P9-03 picks one admissible order
  and records it.
- **P9-F012:** `bank_icon.bmp` and `SEC_icon.bmp` are embedded but never loaded.
  ExAV menus show no bank or securities icon. Owner direction P9-D018: P9-03
  tries them beside Bank and Securities in the web UI as a port addition and keeps
  them if they look right.
- **P9-F013:** status-bar errors beep whether or not effects are on. Settled by
  P9-D017 (P9-Q008): silent.
- **P9-F015:** mnemonic collisions:
  - 工事(&C)/設定(&C) on the menu bar;
  - 一時停止(&S)/ゆっくり(&S);
  - 建物総合(&S)/地表(&S);
  - the two Road (&A) items.

  In addition, `新規作成&(N)` makes `(` the mnemonic.
- **P9-F016:** art loads lazily. Pictures already loaded keep the old season until
  06:00, but a picture first drawn after midnight on day 1 loads the new season at
  once. P9-05 switches the whole map at the repaint (P9-D016).

## Owner question (answered 7 December)

**P9-Q008 — the status-bar error beep.** The owner chose **A** (silent), recorded
as **P9-D017** in the [workflow rules](workflow-rules.json). The error cases
now carry the silent adapted output beside the source beep. The question as asked:

*ExAV comparison.* `MainWindow.showError` calls `MessageBeep(0x10)` on every error
in the default status-bar presentation:
- it plays the Windows "Critical Stop" sound, which belongs to the operating
  system and is not a game asset;
- it does not consult the sound-effect switch.

The message-box presentation relies on the box's own Stop sound instead. A
browser has no system-sound channel, and P9-D010 gates audio on a user gesture.

*Options:*
- **A** — silent: the error icon and a screen-reader announcement carry the cue.
- **B** — a short local error tone, gated by the effect switch and the gesture
  policy.
- **C** — a tone regardless of the switch, as in ExAV.

*Recommendation:* **A** (accepted).

## Retained source observations

- Startup speed is Normal only because the designer never sets the interval.
- Fastest is CPU-bound and single-player.
- The toolbar Diagram button calls `show()`, while Rail → ダイヤ設定 calls
  `toggle()`.
- The toolbar Building button is bound at runtime by the generic plugin (toolbar
  index 10). Its menu item and the button are separate commands that both call
  `MultiSelectorController.create`.
- The Time and day/night buttons and Bulldoze have no menu equivalent.
- Construction effects play on the step that completes a voxel, never on the
  decoration step.
- Train movement plays only with the head inside the world.
- A purchase plays its sound before the spend.
- The wheel ignores modifiers and moves one level per event whatever the delta.
  Win32 `Delta<0` (DOM `deltaY>0`) raises the cut.

## Coverage

- **P9-02 rows and decisions:**
  - DEV-A04 (the only row assigned to P9-02) is covered for month and
    06:00/18:00 boundaries and forced appearance. Loader fallbacks are already
    pinned by the geometry dependency review.
  - MAN-E01, MAN-T01, MAN-A01, MAN-W11, MAN-A14 and MAN-A15 gain source fixtures;
    their runtime credit stays with the named steps.
  - Every P9-02 decision (P9-D003/D004/D005/D008/D010/D016/D017) has a fixture.
- **Bound P9-01 actions** in the files these fixtures read:

| Step | P9-03 | P9-04 | P9-05 | P9-06 | P9-08 | P9-09 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Actions | 76 | 24 | 12 | 17 | 9 | 10 |

## Verification and reproduction

```sh
python3 scripts/workflow-fixtures.py --check
python3 scripts/workflow-fixtures.py --check --source-root /path/to/freetrain-exav-archive
python3 -m unittest scripts/tests/test_workflow_fixtures.py -v
```

Fresh verification on 7 December:
- the offline and original-Git archive checks pass for 141 cases, 53 files, 82
  excerpts and 8 whole-tree claims;
- after the P9-Q008 answer, the fixture was re-signed against the amended P9-01
  review (inputs are read as of the last commit that changed the fixture);
- all **23 oracle regressions** pass.

No browser spec was run, because this slice has no runtime change.
