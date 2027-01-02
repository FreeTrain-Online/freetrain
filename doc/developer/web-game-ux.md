# Web game UX contract

**Owner policy update — 22 October 2026:** [prototype Save 1 support is retired](../parity/parity-runtime-policy.md). Unsupported inputs report an error and preserve the current world/files; automatic and manual prototype writes are disabled. Earlier Save 1 compatibility/continuation statements below are historical and superseded. Canonical-world persistence remains open.

This is the implementation contract for the FreeTrain Online game UX.
Preserve the authority, readiness, focus and canvas-lifecycle requirements as
feature slices extend the game. [P1 spatial integration](../parity/parity-spatial-integration.md)
now supplies protocol 3, profile-aware geometry and checked target alignment;
the reference game retains explicit prototype/Save 1 compatibility.
English and Japanese are acceptance languages.

Future parity slices use the original manual's chapters 2–4 as the player-workflow
oracle. The [manual mapping and browser adaptation contract](../parity/parity-manual.md)
specify toolbar shortcuts, focused construction windows, station/platform tabs,
purchase versus owned-train placement, and independent timetable management.
The [online-manual supplement](../parity/parity-online-manual.md) adds group timetable
inheritance/reparenting, terrain modifiers, revised creation routes and recovery
guidance, subject to its explicit source gaps and coverage dispositions.
Those are planned subsystem requirements; the operation table below continues to
describe delivered behavior only.

## Implementation status

The production app now uses the approved visual foundation:
a fixed viewport, a 40 px desktop command bar and tool strip, square
controls, semantic surface colors and overlay panels. From 640 px wide, panels
open beside the tool strip; Selected object, Session and the building catalog
open at the right edge. At 1280×720 the canvas
measures 1240×680 (91.49% of the viewport). Panels preserve its element, bounds,
image decodes and live camera. Narrow layouts use a tool row and bounded sheets;
long content scrolls inside the panel or session dialog.

The tool strip holds groups (`toolStrip` in `game-ui.ts`). A group's button opens its
first task and a horizontal toolbar of the group's tasks; choosing one closes the
toolbar, and so do Escape, a letter shortcut and a press anywhere else. The open
group's button returns to Inspect. Track holds the slopes, special
rails and garage; Railway accessories the signals, speed limits and poles; Road the road accessories and cars; Stations the platforms and passages;
Land the ground cover, fences and land trading. The soccer stadium is a City buildings
design without a button or letter of its own. Letter shortcuts and
menu items open an exact task without the toolbar. The Trains button, after Inspect, works
the same way with the pages of the Trains panel: Train placement, which it opens first,
Train trading and Diagram settings (`fleetStrip`). Its toolbar may cover the panel, and
with the toolbar open the button closes the panel. Road accessories (X) is left out of
the strip and the menu unless an enabled pack supplies some. The toolbar shows icons only, always
lines up with its button and may cover the task card; in narrow layouts it hangs below
the strip. Strip and toolbar icons are monochrome.

Task cards show an illustration of their subject, as ExAV's building panels do.
[task-preview.ts](../../web/src/lib/task-preview.ts) composes it from the same
installed sprites as the map, so it follows the season and the time of day.
Every picture uses the same zoom (`taskZoom`); a tall subject gets a taller picture.
A city building of variable height is framed by its tallest form, so its picture keeps
one size at every height; a form too tall for that zoom is shown at zoom 1.
[TaskPreview.svelte](../../web/src/TaskPreview.svelte) shows one picture, and
[DirectionPictures.svelte](../../web/src/DirectionPictures.svelte) offers one per
direction in place of a list. Small screens (at most 639 px wide or 600 px high,
[small-screen.ts](../../web/src/lib/small-screen.ts)) neither show nor draw these
pictures; the direction buttons keep their places and show only their names. A road design has a single preview: the pattern of
ExAV's road panel. Its task card centers the junctions and crops the outer roads,
so that the picture is about as tall as the others.

The first playable slice includes picked train/station/building/track inspectors,
clock controls, explicit rail/removal Confirm and Cancel, and access to every
previous operation through Game, View and the command bar's players button,
which opens Session (the Menu list's Session entry where narrow layouts hide it). Train operations capture the
selected ID; station edits retain the selected ID and original revision through
confirmation. Catalog choice is independent of map selection. Manual input
requires deliberate canvas focus, Inspect, a selected manual train and its owned
lease. Panel/menu focus and session transitions release held input.

Before a session is usable, a mandatory localized dialog covers a separate,
immutable local demo scene. Its fixed 48×96 coastal landscape uses the complete
terrain read model and prepared recipes: continuous quarter slopes, the global
water plane, realized forests, terraces and cliffs. A decorative railway circles
the island near the shore, with long straight/diagonal sections and a locally
animated train. The lowest beach level has no trees, and the backdrop has no
creek. Static scenery/rails are cached; train animation pauses while hidden or
when reduced motion is requested. Desktop framing shows the whole island, while
portrait uses a closer view, independently of the live camera.
Bootstrap, joining/synchronizing, sign-in,
connection loss, renewed authentication, incompatibility, leaving/failed leave
and render failure have distinct presentations. Authorized discovery/join remains
automatic. Chrome appears only after a coherent live read, decoded images and a
successful first live draw. The demo never enters the session model or save and
command paths. If its images fail, session controls remain available over a
plain background.

The remote client exposes observational connection stage, retry time and
reauthentication metadata. It still owns transport and backoff. A failed Leave
latches revocation intent and offers only Retry leave; late reads/results cannot
reopen the old game. Confirmed leave discovers access policy while retaining the
signed-out gate until explicit authorization. Same-world reconnect restores the
live camera after synchronization; a different epoch clears selection/geometry
and uses initial framing. Uncertain commands are not replayed. A same-socket
resync retains the pending mutation until its acknowledgement or disconnect.

Production owners are [App.svelte](../../web/src/App.svelte) (composition, panels,
menu and derived gate), [MapView.svelte](../../web/src/MapView.svelte) (persistent
canvas, separate demo/live cameras, readiness and tools),
[PanelFrame.svelte](../../web/src/PanelFrame.svelte) (bounded nonmodal frame),
[SessionGate.svelte](../../web/src/SessionGate.svelte) (mandatory dialog/focus), and
[game-ui.ts](../../web/src/lib/game-ui.ts) (typed delivered-operation registry).
[DecisionModal.svelte](../../web/src/DecisionModal.svelte) uses the browser modal
top layer for dirty-edit and shared-world replacement decisions; it traps focus,
makes background controls inert and consumes dismissal gestures.
[ui-preferences.ts](../../web/src/lib/ui-preferences.ts) and
[SchemeSelect.svelte](../../web/src/SchemeSelect.svelte) own scheme validation and selection.
[The bundled color scheme plugin](../../plugins/online.freetrain.ui.schemes/plugin.xml)
carries the curated surface roles from UX0.
Existing shell-model, save-transfer and remote-session-client remain the command
and authority boundaries; no simulation/protocol/save-format change is introduced.

UX2 completes the current workflows. A station draft blocks panel close/switch,
retargeting, tool changes and explicit session navigation with Apply / Discard /
Keep editing. Apply navigates only after a successful authoritative result for
the original draft; rejection retains the decision. Revised/deleted targets keep
the original draft visible and disable Apply until explicit Reset/Discard.
Disconnect and epoch replacement override the decision, discard the interrupted
draft with feedback and submit nothing. Native input/IME Escape remains local;
Escape from other panel controls opens the dirty decision or closes one layer.

Save load/upload now opens a modal naming the consequence for every participant,
with captured epoch and slot/file, explicit Confirm load and Cancel. A pending
save excludes other local world mutations, panel transitions and Leave; it is
never replayed. Catalog choice, construction parameters and local view options
survive panel switches; the save list starts from the checkpoint each time. Closing a panel restores its launcher (the
Game button when a menu item has gone); picked inspectors restore the canvas.
Panel headings receive initial focus, and station actions stay in a fixed footer.

A primary panel clears construction geometry while preserving tool/options.
The full tool card resumes after Close with a fresh target required; while a
panel occupies the map, the context line explains suspended targeting. This
avoids overlapping Confirm and panel actions in compact layouts. Middle and
Space drag consume their entire gesture even when Space is released first.
Toolbar zoom and Find train use the measured unobscured map region; a zoom
percentage is shown without live announcements. Target revision changes cancel
stale construction geometry, and late acknowledgements cannot clear a newer draft.

Settings and every session gate offer Evergreen, Classic blue, Slate and Plum.
Selection updates semantic root colors immediately; only the allowlisted ID in
`{version: 1, scheme}` is stored under `freetrain-online.ui.v1`. Missing, corrupt,
obsolete or invalid preferences use Evergreen. The preference is applied before
mounting the app and survives demo/live, refresh and Leave. Language is stored
under `freetrain-online.locale`. No credentials, leases or world drafts are persisted.
Run/Pause uses one stable button derived from confirmed clock state; keyboard
focus stays on that button when its action changes. There is no Step button (ExAV has none); N on the focused map still steps a paused clock.
Since P9-04 the clock group is ExAV's Time control: that toggle, a speed drop-down launcher
naming the confirmed rate (一時停止, the two viewing presets, ゆっくり, 普通, 高速, 最高速, one item
checked; a speed also resumes a paused clock). See [P9-04 clock](../parity/parity-workflow-clock.md).

UX3 adds explicit Expand/Reduce controls to narrow portrait sheets. Initial sheets
are capped at 52% of the stage; short windows use side sheets. Primary controls
have at least 32 px desktop and 44 px coarse-pointer targets, including square
icon buttons. Nonmodal panels expose named dialog semantics. Command/tool
bars have one Tab stop each, arrow/Home/End navigation and visible focus; Game
supports Up/Down/Home/End. Native fields, composition and browser modifier
shortcuts retain their own behavior. Meaningful tool/selection/driving state is
announced to screen readers without a visible map label; command results remain
separate, and ticks and pointer movement are silent.
Command results are the news ticker's latest line (P9-08, ExAV's status bar; there is no timed status line since
OWNER-MESSAGE-TICKER-2026-12-08) and are announced once by a hidden live region, or failures also stay as message
boxes; failures also stay beside station/tool edits and in the news ticker's history.
Role, save and lease explanations are available as readable text, including for
keyboard users whose disabled controls cannot receive focus.

The shell follows the visible viewport's height/offset for keyboard occlusion.
Pinch magnification preserves layout dimensions instead of shrinking the game
again. Safe insets remain part of the shell padding. Panels and gates scroll
internally, and sheet expansion never changes the canvas camera or bounds.
Only the existing locale preference and versioned allowlisted scheme ID are
persisted; appearance and audio intent stay local to the running app.

Verification lives in `../web/tests/browser/*.ts`,
the shell/map/persistence/multiplayer journeys and shell-model tests. Integrated
evidence covers six required viewport sizes, English/Japanese, DPR 1/2 and live
DPR changes, doubled text, coarse-pointer and reduced-height emulation, preset
contrast, focus/cancellation, authority and independent local UI. The profile
runner supports `FREETRAIN_ONLINE_PROFILE_EVIDENCE` so new evidence does not overwrite
the UX0 baseline; it also measures 30 panel opens and verifies canvas identity,
camera, bounds and unchanged image decode count.

Native desktop browser zoom, Japanese IME, physical touch/virtual keyboards and
safe-area devices still need recorded checks. Chromium
emulation does not establish those results; no other-engine coverage is claimed.
UX3's implementation and automated evidence do not close the remaining device
acceptance gate or establish game parity. Neither the adaptation/input work nor
the regression closure requires additional game logic. Roads, terrain, building
placement and other deferred gameplay retain their parity-plan prerequisites.

## Current operations and destinations

Every row describes a delivered baseline operation. IDs refer to registry
entries; a panel's fields and entity actions are deliberately not toolbar buttons.
“Mutation” means live Owner/Operator, connected, no pending mutation or save;
the server remains authoritative. Owner-only saves retain the current frontend
policy, including list/download, even if service permissions are broader.

| Stable ID / current source | Destination and behavior | Availability / preserved detail |
| --- | --- | --- |
| `game`, `saves`, `settings`, `help` / App, SaveControls | Game menu → one primary panel. Since P9-03, ExAV's seven menus (`menuGroups` in game-ui.ts) sit under four command-bar launchers, Game, View, Railway and Construction (`menuBar`), from 1,100 px; narrower layouts have one Menu launcher listing them: tool items open the same task as the tool strip (never toggling it off) and may pick the source mode; [P9-03 menus](../parity/parity-workflow-menus.md) | Always reachable in live chrome; tool items share the strip's availability (`toolAvailability`); diagnostics retain prototype limitations |
| `run`, `pause`, `step`, `setPlaybackRate` / App → model.send | Top clock group; one Run/Pause presentation derived from confirmed paused state, the P9-04 speed drop-down (`clockMenu` in clock.ts; the launcher names the confirmed rate); Step is the map's N shortcut only, with no button | Mutation; Step only paused; do not optimistically flip the clock; rates Owner-only, Operators pause and resume at the confirmed rate (P9-D004) |
| confirmed tick, cash / App | Top summary; compact overflow on constrained widths | Read-only; `Intl.NumberFormat(locale).format(BigInt(value))`, no floating-point conversion; tick is not a wall clock |
| `inspect` / MapView | Exclusive default tool, selection → inspector; a right click on a station opens its inspector at Station information (P9-12, Station.onRightClick), elsewhere nothing | All live roles; primary click picks; primary drag >3 CSS px pans without selecting on release |
| `settings`, `view` options / App, MapView | Game → Settings → Options (ツール → オプション: messages, bankruptcy) and View (poles, trees, Station names and Train names with font, size in points 8–16, colour and a black sample) (P9-14) | Local options for every role, applied and kept per browser at once (no OK/Cancel); a refused write shows an alert in the panel and the choice holds until reload; the bankruptcy amount stays an Owner-applied world rule |
| EN/JA terms / `web/src/locales/glossary.json`, `check:locales` | Every panel, task card and dialog (P9-15) | One English word per Japanese term (48 glossary terms; exact terms fix every label whose Japanese matches); every panel family fits at 1280 and 360 px in both languages with no split Latin word |
| `plugins`, `about` / App → InstalledContent, AboutDialog | Game → Help → Plugin list (プラグイン一覧) and Game → Help → About FreeTrain Online (P9-13): modal dialogs; the plugin list sorts by its column headings (aria-sort); About has Copy details | All live roles; read-only, page state; never pause shared time; Escape/OK close with focus back on the launcher |
| `landValue` / App → LandValueInspection | View → Land value inspection (地価の検査, P9-12): hint, then the pointed ground location and its current land value and ownership on hover, click or tap; the click never selects | All live roles; authoritative land query; pointed location is page state, cleared with the world; Close/Escape/menu item end it |
| `rail`, `demolish` / MapView → model.send | Exclusive tools; compact card with target, Confirm, Cancel | Mutation; choose target then confirm; no pause on tool entry |
| `rail-level`, `rail-shape` / MapView | Tool card fields; level 0/1; eight existing shapes | buffer, eastWest, northSouth, curveSE/SW/NE/NW, junctionE only; parameter changes invalidate geometry |
| `rail-alignment`, `rail-anchor` / MapView | Free/four/eight-direction target alignment, optional anchor, direction/distance and read-only server check | Single target only; bounds/alignment check precedes Confirm, never substitutes for placement/cost validation; cancel/context/epoch changes discard pending checks |
| `confirm`, `cancel-draft` / MapView | Tool card footer, immediate actions | Confirm needs a target with a matching server bounds/alignment check; removal needs a current track/revision; pending prevents duplicate submission; Cancel sends nothing |
| `inspector` / map pick and App details | Selected train/station/building/track panel | Stable ID; track identity is coordinate tuple + world epoch, revision is an edit precondition; never fall back to first entity |
| `controller`, `take-control`, `release-control` / App → model | Selected-train inspector; confirmed controller select, holder and handoff buttons | Mutation; controller change retains lease acquisition path; Release only own lease; selection never acquires control |
| `manual-input` / MapView → model.input | Focused map, Inspect, selected manual train, matching local lease; accessible driving status | Shift pass, Up depart, Down reverse, Left/Right junction; 150 ms renewal path and server expiry retained; no automatic reacquisition from held keys |
| `rename-station` / App → model.saveName/resetDraft | Selected-station and selected-platform inspectors: one name field, saved when it loses focus (Return leaves it, Escape restores the name) | Mutation, trim/nonempty, max 128, target ID and its name captured with the edit: a peer's other name wins, while a revision changed by trains or the clock is sent again; an empty or refused name goes back to the current one; a platform's name goes in `editPlatformProperties` with its current connection and bell, and those two save the same way when picked (`savePlatform`), so a platform has no Apply, Reset or unsaved-changes dialog; the save never sets `pending`, so the click that took the focus still works; preserve compositionstart/end, isComposing/keyCode 229 safeguards |
| `catalog`, `catalog-choice` / App → model.selectCatalogItem; prototype harness → model.selectBuilding | View → Building catalog with 13 categories in source menu order (P9-10), chosen from the Category tree (P9-11: menu groups, categories, City buildings' and ground cover's source groups): stations, platforms, passages, railway accessories, signals, speed limits, electric poles, special rails, roads, city buildings, ground cover, fences, special structures; each task's Choose from catalog opens its own category; searchable source-art cards whose choice opens the matching task and page | [Catalog foundation](building-catalog.md): local browsing, dimensions/costs, two signals and 54 accessories; cards select a building tool, with authoritative preview/confirmation kept in the task. The original five-entry inspection catalog remains in the prototype harness |
| `view`, `height-cut` / MapView | Map navigation button beside the zoom controls showing the level; it opens a vertical slider 0..levels-1 labelled なし/地表/±n (P9-06); Shift+wheel and Alt/Option − / + / = step it on the map | All live roles; distinct from construction level; hidden target offers explicit Raise height cut action; per map view, reset to なし for a new world |
| `hide-trees` / MapView | View switch Show trees (P9-06); ExAV's drawing-range debug option is not ported (P9-06-A07) | All roles; per-browser `localStorage` (`freetrain-online.map-view.v1`), trees shown by default, per-field fallback; never world state |
| `day-night`, `season` / MapView | Day and night: Follow clock / Always day / Always night; Season: Follow calendar / Always spring–winter (P9-05) | All roles; per-browser `localStorage` (`freetrain-online.appearance.v1`), Follow on a missing or invalid value; never world state. Follow switches at 06:00/18:00 and shows a new season from 06:00 of its first day. Tool and catalog previews redraw with the map |
| `recolor` / MapView | View switch | Local appearance only; decorative water/fence/slope explanation in Help |
| `zoom-in`, `zoom-out`, `reset-camera` / MapView | Map corner cluster and View actions | All live roles; wheel zoom at pointer, buttons at unobscured map center; reset explicit |
| `minimap`, `minimap-toggle`, `minimap-centre` / MapView | View switch Show minimap; folded-map button beside the zoom controls; the minimap above them (P9-07) | All live roles; per-browser `localStorage` (`freetrain-online.minimap.v1`), default on; starts collapsed under 640 px; click/tap/drag or arrows/Home centre the map at the unobscured centre and release train following |
| `signal-link` / TrackControls → SignalLinkControls, SignalInformation | Signals task: Track action → Link monitoring points, or the button on a pass-monitor signal's card (STRETCH-TRAIN-SIGNALS) | Mutation: replaces the points of one signal, at most 64; pick the signal, then points on the map, then Confirm links; a peer's change of the same links or a lost signal or point resets the draft with a message; Escape or Cancel sends nothing. The map shows links and reserved track while the task is open or the signal or point is selected; Observers see the card without the button |
| `train-strip`, `train-strip-choice`, `train-strip-follow` / MapView → TrainStrip | Above the minimap, in its window and as wide as it: one numbered button per train in train-selector order, with group names when more than one group has trains; three rows (two under 640 px), then scrolling with the shared scroll bar. A line below names the chosen train and its state, with Follow and Train information; with no choice it counts every state, also those at 0. View sub-option Display train control strip under Show minimap (STRETCH-TRAIN-STRIP; from FreeTrainSDL, no ExAV counterpart) | All live roles, no command. Per-browser `localStorage` (`freetrain-online.train-strip.v1`), default on; collapses with the minimap. State by color and mark: moving, waiting, stopped at a signal, emergency stop, unplaced. A click chooses or clears and rings the train on the minimap without moving the map; a double click chooses and follows it (an unplaced train is only chosen). One tab stop: arrows, Home/End, Enter/Space; Escape clears. The choice is world epoch + stable train ID: kept over a reconnection, dropped on sale or replacement |
| `train-selection`, `train-move`, `train-follow` / App → TrainInformation | Train information panel (View → Train information, which also carries the map window's 列車追跡; P9-07, P9-03-A14) | Local; Move frames once and ends following; Follow survives reconnection to the same world, stops on pan, unplacement, removal or replacement |
| `find-train` / MapView | Selected-train inspector and View → selected train | Frame selected stable ID, avoid panel occlusion; absent selection explains “Select a train”; no first-train fallback |
| `message-style`, `news-ticker` / App → MessageSettings, NewsTicker | Settings → Game message display: Show news ticker, then news ticker or message box; the ticker first in the map controls (P9-08) | All roles; per-browser `localStorage` (`freetrain-online.messages.v1`), news ticker style and ticker on by default, per-field fallback (a stored `status` style reads as the ticker); silent; never world state |
| `sound`, `sound-effects`, `sound-volume`, `music`, `music-track`, `music-volume` / App → MusicControls, SoundEffectControls, sound-effects, browser-audio, bgm | Game → Settings → Music & sound effects (owner direction 15 December 2026): Music (None, Ambient or Choose track, volume) and Sound effects (Play sound effects for the three effects, departure bells and station sound (P9-09), an effects volume, the bell preview) | All roles; per-browser `localStorage` (`freetrain-online.sound.v1`), on by default, per-field fallback; output starts at the first click or key press; construction/train only where visible, purchase/placement for own commands; disabled without Web Audio; nothing replayed on refresh/reconnect/load; never world state |
| `language` / App → model.setLocale | Settings and every session gate | en/ja, preserve existing locale storage/migration; no credential persistence |
| `color-scheme` / new UX scope | Settings dropdown and session gates, independent local preference | Curated presets only; no free color picker, arbitrary stylesheet URL, or shared-world command |
| `save-slot`, `write-new-save`, `write-save`, `load-save`, `delete-save`, `confirm-delete-save` / SaveControls | Saves panel: a scrolling list of cards (minimap, world name, time saved), always five cards high beside the details and four above them, long names cut with an ellipsis, the checkpoint first (a placeholder when there is none), then the slots in the order they were created; Save in new slot below the list; details of the selected card under its world name (one line, cut with an ellipsis), author and description included (a dash when not set), with Save/Load/Delete beside it, or below it in a narrow panel; beside it, both columns end on the same line when the description is long enough to scroll | Owner-only current frontend policy; the checkpoint is selected each time the panel opens, or nothing when there is none, and Save/Load/Delete need a selection; checkpoint read-only, never deleted here; Delete asks in a modal that names the save, and leaves nothing selected; a new slot goes to the end and is selected; no new slot at the server's limit; a progress text while the server works, no message on success, and a failure in a popup the player closes |
| `download-save`, `upload-save` / SaveControls | Saves panel; Export after Delete downloads the selected save, the checkpoint included; labeled JSON file input | Owner-only frontend policy; upload max 1 MiB, clear file input after selection; invalid data leaves world intact, and a popup says why, with the server's reason (English) for invalid data and with what an unsupported save, uploaded or in a slot, needs; cancelling an import shows no message |
| `replace-world` / SaveControls | Modal over Saves; shared consequence and explicit Confirm load/Cancel | Owner, current epoch, slot/file captured; load/upload replaces shared game, clears input and starts paused; no automatic retries |
| `session`, `reconnect`, `leave` / App → model | Toolbar launcher shows the connected-player count; Session panel lists connected players and roles (own row marked) with Reconnect and Leave; unresolved results are posted as messages | Reconnect unavailable during leave; leave blocked during save; mute audio/clear secret; Retry leave after failure |
| `connect`, `retry`, `retry-leave`, `reload` / App, remote client | Mandatory session gate; access-key form / recovery actions | Automatic discovery/join remains; empty key allowed only when anonymousAccess is true; incompatible requires update/reload |

`game` is a menu (since P9-03, one of four menu launchers), the other launchers open one panel. On narrow layouts the Menu list
also contains View and Session and cash/tick overflow. No current
operation is removed until its replacement destination works, including saves,
reconnect and Leave. Keep disabled mutation explanations keyboard accessible;
do not rely on a disabled button's hover tooltip.

## Interaction and focus transitions

Exactly one of Inspect, Rail, Demolish is selected. Clicking the active
construction tool returns to Inspect. A different tool/parameter clears held
input, releases stale pointer capture and cancels geometry, without commands or
clock changes. Confirm clears submitted geometry on success, retains a correctable
draft on rejection, and leaves the tool selected. An uncertain outcome locks the
submitted draft against replay; require fresh authoritative review/targeting.

Construction follows ExAV's controllers with a mouse (StructPlacementController,
MultiSelectorController, PlatformController, StationPassagewayController,
RailRoadController, AbstractLineController, SlopeRailRoadController,
RectSelectorController, BorderSelectorController, MountainController,
TerraceController): there is no confirmation step, and removal acts on click
as placement does. One-point tasks (City buildings, station
buildings, platforms, stairs, railway accessories, signals, poles, slope speed
markers, slopes, the Remove tool's single objects, and their removal modes)
quote the pointed voxel or object as the pointer moves and build or remove on a
left click; after a build the outline returns under the resting pointer. Line
and area tasks (track, road, bridges, girders, tunnels, garages, speed limits,
passages, land, ground cover, fences, terrain rectangles, terraces in batch,
scenery, the Remove tool's lines, and their removal modes) take their anchor
with the first click; the far end then follows the pointer and the second click
applies it. Single-corner terrain changes (a quick click while painting, a
terrace) apply on the click. Leaving the map clears a hover quote (an anchor
stays). Touch taps, typed coordinates and Check keep the explicit review and
Confirm, as does a removal opened from an inspector's Remove button: the pointer
crossing the map does not replace that quote. [placement-hover.ts](../../web/src/lib/placement-hover.ts)
tracks the pointed target; each task owns its quote.

A legal quote that places something shows its art, translucent, as ExAV's
controllers do with `drawAlpha`: a tool with only an outline is unfinished. The
ghost replaces the outline, route line and end marks (`MapGhost.covers`). They
stay where the art says too little: illegal quotes, removals, skipped cells, art
that cannot be loaded, bought land (its art can look like the ground around it)
and the half and front of a half-voxel building. A picked start is marked until
the first quote, and Shift-clicked nodes always, since another Shift-click takes
one out. Crosses mark what a build destroys, except the hill a tunnel drills. [rail-ghost.ts](../../web/src/lib/rail-ghost.ts) has the rail,
slope and train sprites, `coverPreviewLayers` in
[land-edit.ts](../../web/src/lib/land-edit.ts) bought land and ground cover, and
[map-ghost.ts](../../web/src/lib/map-ghost.ts) prepares and draws a ghost.
Special rails show their own pieces, where ExAV shows plain track, and a train
to be placed shows its cars, where ExAV shows nothing. A forest's trees are an
example: the server scatters the real ones when it plants them.

One primary panel, one optional compact tool card, one menu and one modal are
enough. A panel may coexist with a selected construction tool, but targeting is
suspended, its old geometry cleared, and its tool card says “Close panel to
choose a target.” Closing resumes the tool with no target. Never overlap Confirm
with panel/map navigation. Narrow and compact layouts can put tool options in
the primary sheet; this is the same state, not a second panel.

| Event | Transition |
| --- | --- |
| Same panel launcher | Close, subject to dirty-edit decision; return focus to launcher |
| Other panel launcher | Request panel switch; retain safe filters/options; gate dirty edits before switching |
| Pick object in Inspect | Select stable entity and open/update inspector; a dirty old inspector requires Apply/Discard/Keep editing before retargeting |
| Close dirty form, select different object, switch tool | Modal offers Apply, Discard, Keep editing; Apply is only enabled with valid target/authority and follows normal confirmation; do not navigate until accepted |
| Entity deleted/revised, role lost | Show unavailable/conflict with original draft; never retarget; disable Apply when invalid, offer explicit Reset/Discard; revision change never silently updates draft precondition |
| Disconnect / epoch change / leave | Safety transition overrides dirty decision: clear targets/geometry/input; no submission; explain interrupted draft; never restore it into another epoch |
| Open/focus panel/menu/modal | Clear held keys, cancel map gesture/capture; lease is not implicitly released; renewal does not resume |
| Modal closes | Restore initiating control if present; otherwise safe current panel/launcher; never submit on focus |
| Deliberate construction entry / panel close to targeting | Focus canvas with preventScroll and announce tool; no pointer event replay |

Escape acts once in priority order: mandatory session modal consumes it; a
dismissible modal cancels; menu/popover closes; focused form control keeps native
editing/IME behavior; primary panel requests close; draft cancels; construction
returns to Inspect. A form's native Escape must not cascade to world cancellation.
No Escape closes two layers. Modal background is inert (DOM and map handlers),
focus trapped; backdrop dismissal consumes pointer-down/up and cannot click
through. Nonmodal panels have labeled regions and initial heading/first control
focus; do not claim aria-modal or trap focus. Panel scrolling consumes wheel;
empty overlay space alone passes input through.

Map panning: drag threshold retained; middle drag in all modes; Space+primary
outside editable/IME controls. A moved/cancelled gesture never picks/builds on
release. Manual arrows/Shift run only with deliberate canvas focus, Inspect,
selected manual train and owned lease. They never pan the camera. Reset held
input on blur, hidden tab, overlay focus, tool/parameter change, disconnect,
epoch/target/controller change and lease loss; preserve reset delivery/server
expiry. No stored key state resumes on focus. Toolbar keyboard navigation uses
roving focus (arrows within group, Home/End); Tab enters/exits groups. Native
select/input arrow keys win. Assign no new global letter shortcuts in UX1. P9-03 adds
ExAV's only chords, Ctrl+Q (Leave game) and Ctrl+M (focus the map), on the physical key
and never with Cmd, Alt or Shift.

## Session gate state machine

UI presentation derives from existing client/model state plus asset readiness;
it must not be encoded as a second transport or simulation. `loading` covers bootstrap/join/resync; UX1 adds observational stage and retry-time
metadata while keeping transport ownership in remote-session-client. A 401 after
authorized use is presented as authentication required again, without guessing
expiry versus revocation. Loading denotes an attempt in flight; Retry now is
available only during disconnected backoff. Do not infer causes from guessed timers.

| State | Entry / displayed scene | Actions / next state |
| --- | --- | --- |
| bootstrap | Initial or explicit reconnect; demo and Connecting status | Existing discovery automatically → sign-in / joining / unavailable / incompatible |
| sign-in | bootstrap 401 or confirmed deliberate leave; demo, welcome/key/language | Connect (single in flight), invalid key inline, anonymous hint only if advertised; accepted → bootstrap |
| joining / synchronizing | Bootstrap validated; WebSocket join or resync pending; demo | Loading game; timeout/failure → unavailable; current-generation coherent snapshot → wait for render |
| live-ready | Current client ready + validated coherent authoritative read + live required images decoded + first live draw ready, no leave latch | Reveal live scene/chrome atomically, Inspect/no draft/held keys; no extra click for authorized autojoin |
| disconnected | A formerly ready transport loses socket or coherence; swap to demo | Existing bounded automatic backoff, status; Retry now only between attempts, Leave game; uncertainty stays visible |
| unavailable | Initial network/5xx/timeouts; demo | Cannot reach game, retry policy/actions as above, no stale editable world |
| auth-required again | 401 after prior authorization; demo; clear credentials/displayed read | Explain sign-in needed again without asserting expired vs revoked unless known; sign in → bootstrap |
| incompatible | 426 / compatibility mismatch; demo or plain fallback | Explain client/server mismatch; Reload after update, language and Leave where authenticated; no retry spin |
| leaving | Explicit Leave; generation invalidated, read cleared, demo; close other overlays | Signing out; prevent reconnect/Connect/duplicate leave until revoke resolves |
| leave-failed | revoke request times out/non-ok; demo | Retry leave; preserve leave intent latch; no Retry now/reconnect path into old cookie session |
| render-failed | Required live assets fail; demo if usable else plain canvas | Actionable Reload/retry assets + Leave/language; never expose unusable live input; sign-in/retry do not depend on demo assets |

Existing model `generation`/client disposed guards reject late command/read
callbacks; extend that discipline to asset/scene completions. The leave latch
survives failure until revocation is confirmed; UX1 blocks ordinary reconnect
after leave failure. Successful leave reconnects to discover `anonymousAccess`
while preserving deliberately signed-out presentation; it cannot reveal an old
world without explicit authorization.

Store live camera in memory separately before showing demo. Same-epoch reconnect
uses a fresh authoritative read then restores camera; different epoch resets
selection/drafts and initial framing. A pending accepted/rejected command belongs
to its submitting generation/draft; reconnect never replays it. Keep unresolved
feedback across modal → game and demand user review, not a false success toast.
Leave is explicit revocation, not merely a socket close.

Demo is a bundled immutable scene rendered locally with existing assets; its
epoch/IDs are presentation-only. No service requests, save/catalog subscriptions,
commands, lease acquisition or input routing use demo entities. Separate
`demoScene/demoCamera` from `liveRead/liveCamera`; don't assign demo to model.read.
The development mockups use a local fixture to illustrate this boundary,
not a new game/service endpoint. Demo decode failure leaves an accessible plain
background and all gate actions usable. Scene/modal changes never pause the
shared world. Existing last-operator disconnect policy remains server-owned.

## Component and state ownership

| Owner | State / responsibility |
| --- | --- |
| GameShell | Fixed viewport/responsive arrangement, OverlayHost, derived session gate |
| CommandBar / ToolStrip | Registry-driven labels/icons/pressed/expanded/disabled presentation; emit intents |
| UI transition module | `tool`, `panel`, `menu`, `modal`, selected entity `{epoch,kind,id}`, catalog choice, draft identity, launcher/focus destination |
| Inspector panels | Train/station ID-bound forms; rename `{epoch,id,expectedRevision,value,dirty,composing}`; authoritative values separate |
| Tool card | `{draftId,epoch,tool,level,shape,position,targetRevision?,status}`; status local-unvalidated / submitting / rejected / uncertain; relevant change invalidates |
| MapStage / MapView | One persistent canvas/renderer, local camera, pointer capture, high-frequency hover, pending paint; report selection and readiness |
| SessionGate / DemoBackdrop | Mandatory modal presentation; separate demo scene/camera; local decode failure fallback; no session mutation beyond explicit authorized intents |
| OverlayHost / PanelFrame | Named layers, inertness, gesture isolation, focus restoration, bounded internal scrolling; one modal |
| Save panel / existing transfer module | Slots/file/busy/confirmation and HTTP validation; cross-feature busy coordinator excludes overlapping mutation/leave |
| Existing shell model / remote client | Confirmed read/roles/connection, generation/command IDs, pending/ambiguous results, input reset and retries; server remains sole authority |
| Settings/audio | Locale, color-scheme ID, gesture-gated sound, versioned safe view preferences only |

Implement a small typed registry in the frontend using the stable operation IDs
and behavior kinds described above. Keep entries limited to delivered operations
and shell destinations; handlers continue through the model/transfer modules.
The UX1 model accepts selected train/station identities and captures station
revision with its draft. Compatibility defaults remain for existing model clients;
the production inspector passes picked IDs. Capture the target across async lease
acquisition and recheck generation, epoch and target before the controller command. Keep one pending world mutation; held-input reset/renewal
retains its existing transport path and must not be accidentally queued behind
an open panel. Do not build a generic command bus/plugin framework.

Keep canvas instance, asset decode cache and camera outside panel lifecycle.
Opening a panel never changes canvas bounds or calls home/setRead just for panel
state. Shared read updates still drive actual world redraws; pointer movement
must not publish through the entire shell. Version safe preferences (locale,
color-scheme ID, audio intent, appearance); never serialize credentials, lease IDs, selected
entities, pending commands, destructive tools or drafts.

## Visual and responsive tokens

CSS px / initial values; mockup CSS is a review fixture, tokens become shared
production CSS in UX1. Maintain focus contrast and readable Japanese text.

| Token | Value / rule |
| --- | --- |
| `--radius` | `0` on all authored controls, surfaces, tooltips, badges, menus, dialogs |
| `--space-1/2/3/4` | `2px / 4px / 6px / 8px`; controls 2–4 px, group gap 4 px, panel padding 8 px |
| `--bar`, `--strip`, `--target` | Fine pointer 40 / 40 / 32 px; coarse 52 / 52 / 44 px; narrow strip becomes top tool launcher |
| `--panel` / tool card / modal | 352 px (range 320–384); card ≤320; modal ≤440 px; all bounded by visible viewport minus safe insets and 8 px shadow clearance |
| `--surface`, `--field`, `--ink`, `--muted` | `#d4d4cc`, `#fff`, `#182522`, `#404c46`; opacity only for disabled decoration, keep explanation readable |
| `--border`, `--raised`, `--inset` | 1px `#66716b`; light top/left + dark bottom/right; invert edges for pressed/input |
| `--shadow` | `3px 3px 0 #17241e66`; permanent bars border only; no large blur |
| `--accent`, `--focus`, `--danger` | `#184f45`, `#005bd1`, `#8d2920`; active label + inset/aria-pressed, visible 2px focus outline with 2px offset; danger uses text/icon and crossed preview |
| Typography | system sans-serif with Japanese fallback, 13px/1.45 normal, 14px form text, 12px secondary; text zoom allowed; tabular numeric summaries |
| Layers | canvas 0, feedback/navigation 10, tool card 20, primary panel 30, menu/popover 40, modal scrim/dialog 50/51, notifications 60 (not over modal/actions) |

### Scrolling lists

Every list, table or log that scrolls vertically inside its own frame, and the train description in
Trains → Buy trains, is wrapped in `ScrollFrame`, which
draws a 14 px bar in a column of its own whenever the content is taller than the frame. The bar never
fades; native bars do on macOS, iOS and Firefox. Scrolling itself stays native, so wheel, touch and
keyboard work as usual, and the bar adds no tab stop. The scrolling element keeps its own height limit,
border and `overflow` rule; its outer margin and its place in a flex or grid parent go on `ScrollFrame`'s
`style`. Pass `watch` when content changes without resizing an element, such as a textarea's value.

Whole panels, tool cards, menus, toolbars, dialogs and short running text keep native scrolling.
`tests/scroll-bar.test.ts` lists both kinds and fails on a new scrolling frame that is in neither.

### Selectable UI color schemes

Expose a labeled native dropdown in Settings and the mandatory session gate so
the preference is available before joining. Initial presets: **Evergreen** (the
approved mockup), **Classic blue**, **Slate**, **Plum**; localize display names
but persist stable IDs `evergreen`, `classic-blue`, `slate`, `plum`. No free color
picker in this milestone. These are UI schemes; canvas ground, sprites, night,
winter and recoloring keep their separate display semantics.

Use semantic CSS custom properties rather than component-specific hex colors.
These are distinct conceptual roles even when a preset gives them the same value:

| Conceptual element | CSS property | Evergreen background / use |
| --- | --- | --- |
| Menu bar | `--ui-menu-bar` | `#d4d4cc`; permanent command bar and tool strip |
| Window background | `--ui-window-background` | `#d4d4cc`; panel/dialog bodies, menus and neutral HUD surfaces |
| Active main button | `--ui-button-primary` | `#184f45`; enabled primary action, selected/pressed tool and the hint bars in City growth parameters |
| Active alternative buttons | `--ui-button-alternative` | `#eeeee8`; enabled secondary actions such as Close/Cancel |
| Inactive button | `--ui-button-inactive` | `#d0d2cb`; disabled/unavailable actions |
| Window title bar | `--ui-title-bar` | Defaults to the active main button color; independent override supported |

“Active” in this vocabulary means enabled; selected/pressed is still a separate
interaction state conveyed with border/inset and `aria-pressed`. Disabled styling
wins over primary/pressed styling. The mockup is approximately three tones,
with a further disabled shade; its green title bars differ from the gray top
menu bar. Sharing colors must not collapse those roles into one variable.

Schemes are `colorScheme` plugin contributions and define only role values
([plugin authoring](../plugin-authoring.md#color-schemes)); the six presets are the
bundled `online.freetrain.ui.schemes` plugin. The server compiles them into the
content profile, and `ui-preferences.ts` sets the properties above on the document
root. Component styles refer to those properties, never to a scheme ID. A plugin
supplies colors or PNG tiles only: no arbitrary CSS or remote stylesheet is loaded.
Because a property can hold a tile, use it only in the `background` shorthand. Production
keeps the root scheme attribute as local UI state, set from a versioned preference
once the content profile loads and before the app mounts; invalid, missing or
uninstalled IDs fall back to the first bundled scheme, Evergreen. Persist only the ID, not raw
colors/CSS, in safe local preferences, never in world saves or session secrets.

Text colors are not preset options: retain fixed readable dark normal text,
white title/primary text, muted/disabled text and danger text. Keep field
backgrounds white. Curate surface colors around those foregrounds and check
contrast in each preset; do not offer a font-color picker. The yellow notice
surface has a separate `--ui-notice-background` token (initially `#f4e9c6`) with
fixed text/border and meaning; current presets leave it unchanged. Focus rings,
danger/warning semantics, borders and typography remain shared, not a full
Windows appearance editor. A later change may theme notices without changing
the five required roles.

Apply a selection immediately by changing the root properties, without
remounting canvas/panels, decoding assets again, resetting camera, losing form
drafts, changing tool selection or sending commands. Scheme selection itself is
not a dirty form requiring Apply. Keep the same scheme across demo/live and
reconnect/leave; changing settings still follows ordinary held-input focus rules.
UX1 supplies roles/styles; UX2 delivers dropdown/persistence; UX3 checks every
preset's text, focus/pressed/disabled states, notices, English/Japanese layouts,
refresh/fallback behavior and unchanged renderer/session state.

### Responsive layout

Desktop ≥1024 px: 40 px bar + strip, right panel 8 px inset. At 1280×720 the
resting canvas is 1240×680 = 91.49% of viewport (surface, before overlays).
Compact 640–1023: grouped overflow, bounded right sheet; suspend tool targeting
while a primary sheet is open. Portrait <640 with height >600: 44 px targets,
52 px bar plus 52 px tool row; initial bottom sheet ≤52% of stage, Expand/Reduce controls
permits larger content, header/footer always reachable. At height ≤600 use a
side sheet, regardless of portrait breakpoint. The initial narrow rail card is
a bottom sheet too; map remains visible above it. Sheet body scrolls; document
does not. Modals may temporarily cover more map.

**Compact placement (prototype, 30 December 2026).** On a phone (under 640 px wide, or at
most 600 px high with a coarse pointer) the catalog, the map and the task card take turns.
[compact-placement.svelte.ts](../../web/src/lib/compact-placement.svelte.ts) holds the state.

- The catalog always opens over the whole map; the command bar and tool strip stay.
- Pressing a card picks it and shrinks the catalog to a strip along the bottom edge, above a bar with
  the task card's review line, Confirm and Cancel. **Reduce panel** does the same without picking.
  Held sideways, the strip and the bar share the bottom edge.
- The strip shows the picked object and opens the catalog again, with its card in view. Variants,
  colors and directions are on the strip, so changing them keeps the map in view. **Options** unfolds
  the whole task card (height, level, removal); a tap on the map folds it.
- Changing an option in the catalog leaves it open; **Place on map** on the card returns to the map.

Confirm keeps the strip and the bar, for the next object. Cancel (and Escape) first drops the target,
then opens the catalog; so do choosing a tool with a catalog and View → Building catalog. Returning to
Inspect closes the catalog. Placement tools without an open catalog show their card, which the first
tap on the map folds to the bar. The card stays mounted, so its options and quote are kept, and the
camera does not move. Removal and terrain tools keep their cards.

Use `100vh` then `100dvh`, bounded grid `minmax(0,1fr)`, zero min sizes and
logical properties; account for safe areas and visualViewport/keyboard height.
Never solve overflow by clipping controls. Move summaries to menus under text
zoom; preserve native zoom. Panel/map navigation avoids occluded regions.

## P4-09 Track task

The [normal-rail task](../parity/parity-normal-rail-tool.md) extends the existing tool
card and persistent canvas with map/keyboard endpoints, automatic start-level
detection, a manual-level override and
authoritative route/cost/loss preview. Confirm is enabled only for the current
legal query, connection, role and geometry/content identity; cancellation and
late results cannot publish geometry. Unresolved command outcomes remain blocked
through reconnect and are never replayed. Source removal's lower-pier loss list
includes foreign owners. Routing and picking are explained in the manual. The node
count, level state, prompts and progress show only in developer mode
(`web/src/lib/dev-mode.ts`); players see refusals and errors. Every construction card ends
in `TaskReview.svelte`, a review box two lines high: how to use the tool while nothing is
previewed, then the cost or the refusal. Put anything that depends on the preview in it, so
that the card never changes size under the pointer, and keep refusals within two lines
(`tool-cards.spec.ts` measures them). Coordinates show only in developer mode. Both
locales ship with the task, and narrow controls scroll with sticky confirmation. The exact
terrain-to-mixed profile handoff preserves the same epoch, camera and canvas.


Manual driving was removed on 7 November 2026. Train inspection and shared
controller assignment remain; there are no driving keys, hold buttons or control
leases. See [the removal decision and retained improvements](../parity/parity-fleet-manual.md).
