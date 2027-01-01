# Browser regression tests

Tests are grouped by the behavior they protect.

| Suite | Coverage |
| --- | --- |
| `compact-placement.spec.ts` | EN and JA 390 × 844 touch Owner on an empty 30×42 world: the catalog covers the map and hides the task card; pressing a building shrinks it to a strip naming the building, above the review line, Confirm and Cancel; two buildings are quoted and confirmed without the bar or camera moving; the strip opens the catalog again with the chosen card in view, Reduce panel returns without choosing, and Options unfolds and folds the task card; Cancel drops the target, then opens the catalog, as View → Building catalog does; leaving the task closes both. A signal's direction is changed on the strip and in the catalog, where Place on map returns; track collapses on the first map tap and removal keeps its card. At 844 × 390 the strip stands beside the bar. A 1280 × 580 mouse window keeps its panels. |
| `category-tree.spec.ts` | P9-11 EN desktop keyboard Owner and JA 430 px touch Owner on an empty 30×42 world, with a JA Observer peer: View → Building catalog opens the catalog with its category tree (CategoryTreeWnd) shown and the selected node focused; the tree lists Railway/Road/Construction and the 13 categories in source order; arrow keys move focus with selection following it (a WinForms TreeView's AfterSelect), Home/End/Left/Right collapse, expand and reach parents; deep selection reaches City buildings › Half-voxel buildings › Old houses (8 cards) by keyboard and touch, with the localized path; the node holding the current choice is marked; search updates node counts and Show all (全表示) off hides nodes without matches but keeps the selected path; a task's Choose from catalog widens a ground-cover group that hides the current choice; Escape closes; no horizontal overflow at 430 px; the save never changes. Capture: `category-tree-ja.png`. |
| `localization-closure.spec.ts` | P9-15 EN and JA on the city fixture (`city-v16.json`) at 1280 × 900 and 360 × 780: the 17 menu panels, the selected-object inspector (Station list → Station properties), the 17 construction task cards, the building catalog (opened by Signals) and About, Credits, License and Plugin list. On each surface nothing spills past the surface or viewport (wide tables scroll inside), no element clips its own text, no Latin word or number breaks across lines (hashes and URLs exempt), no message key or `undefined` shows, and `html[lang]` follows the language; the save never changes and the page has no errors. Captures `localization-{en,ja}-{family}.png` at 360 px (80). P9-19: every surface also passes an in-page accessibility check (named controls, dialogs, images and regions; resolvable ARIA and label references; unique ids; no positive tabindex; focus inside a modal dialog); the panels include Music & sound effects, the manual dialog replaces the old Help panel, and View → Building catalog opens and closes the catalog at both widths. |
| `pseudo-locale.spec.ts` | STRETCH-LOCALES at 1280 × 900 and 360 × 780 on the city fixture, in the generated test language (`src/lib/pseudo-locale.ts`): the language is chosen in Settings, applies at once and survives a reload; every menu, menu item (panel with its tabs and disclosures, dialog or construction task), the station inspector and every tool strip item opens; unaccented text is refused unless it is a content or world name, an identifier or a credit; no Japanese shows; the longer wording fits (`layout-checks.ts`, shared with `localization-closure.spec.ts`); the save never changes. Captures `locale-<tag>-<width>-<surface>.png`. `FREETRAIN_TEST_LOCALE=sv` takes the same tour in a registered language. |
| `settings-options.spec.ts` | P9-14 EN desktop Owner and a JA 430 px touch Observer on the default canonical world: Game → Settings → Settings comes from `menuItem_option` and holds the message display, smooth train movement (on; turning it off is stored in `smooth-trains.v1`) and bankruptcy (Owner, no owner-only note); View shows ExAV's defaults (poles and speed limits on, station names on at 10 pt sans serif white, train names off at 8 pt yellow, size field 8–16) and the black samples at 13.333/10.667 px; choices apply at once, a size of 20 is refused, `freetrain-online.railway-display.v1`, `station-labels.v2` and `train-labels.v2` hold them and a reload keeps them; Escape closes. The Observer's browser refuses every write: both panels show the alert, choices apply for the page (poles off, train names on, message box style), the smooth train checkbox follows a stored "off" and can be turned on, the bankruptcy rule is Owner-only, no page overflow at 430 px, and after a reload the defaults return; the save never changes. Captures: `settings-options-en-view.png`, `settings-options-ja-view.png`, `settings-options-ja-settings.png`. |
| `content-diagnostics.spec.ts` | P9-13 covers the English desktop Owner and Japanese 430 px touch Observer. Help → Plugin list shows the localized bundled set title and a sortable plugin table that scrolls inside the dialog. Help → About shows the build, protocol, save format, world rules, and project lineage. Save diagnostics explain a missing pack and an older save format without replacing the current save. The spec captures the plugins, About, and save diagnostics dialogs. `optional-content.spec.ts` covers the comma-separated titles for enabled optional sets. |
| `train-signals.spec.ts` | STRETCH-TRAIN-SIGNALS EN desktop Owner and JA 390 px touch Owner, each with an Observer peer, on the generated `trainSignals` save (`TrainSignalTests`: one train waiting at a block signal, one at a pass-monitor signal): the cards of the three new types, the reserved track and link lines, linking and unlinking a point from the card, cancelling, the peer's update, the clock step that lets the train go and exact reopen; placing the new types from the catalog. |
| `inspectors.spec.ts` | P9-12 EN desktop mouse Owner on `city-v16.json` and a JA 430 px touch Observer peer: a click on a station opens its inspector (StationPropertyDialog) and a right click opens it at Station information, which takes focus (StationInformationWindow); a right click on a city building or a platform (`station-controller-v16.json`) opens nothing; the EN "Owner" label stays on one line at desktop and 430 px widths; View → Land value inspection (地価の検査) shows its hint, then the pointed ground and the value from the land query on hover, click or tap, never selecting, over the land value heatmap (structures hidden, one `/api/land/values` value per column, fixed nine-band legend) that closing the panel removes; Escape and the menu item close it; Road → Accessories opens Road construction on the expanded, focused disclosure (no road accessories, 28 cars) and Road → Cars opens the Cars task; the save never changes. Captures: `inspectors-en-owner-1280.png`, `inspectors-en-owner-430.png`, `inspectors-en-land-value.png`, `inspectors-ja-land-value.png`. |
| `catalog-families.spec.ts` | P9-10 EN desktop keyboard Owner and JA 430 px touch Owner on an empty 30×42 world, each with an Observer peer: the shared catalog lists every remaining selector family (platforms, passages, speed limits, poles, special rails, roads, ground cover, fences, special structures) with exact choice counts, localized titles, decoded source art (Mountain2 is the only art-free card) and plugin attribution; a card opens its own task and page (tunnel tool, Platforms tab with West, Passages tab, terrain terrace scope, stadium, land fence/cover action) without changing the save or camera; a new ground choice disables a reviewed quote and keeps its coordinates; choices survive tool switches and search stays per category; Observers browse and select while staying in Inspect. Train purchase lengths are covered by the fleet specs. |
| `sound-effects.spec.ts` | P9-09 (canonical, opted in with `test.use({ soundEffects: true })`: every other context starts with the Sound effects switch off, `fixtures.ts`, because sound starts at the first real click). A Chromium audio-event witness: `AudioBufferSourceNode.start` calls are recorded with the decoded clip's byte length (each ExAV WAV is a distinct size) and lead time. **EN desktop Owner** on an empty 40×48 world at Y1-1/3 (Tue) 09:00: before any real gesture untrusted clicks open Game → Settings → Music & sound effects with Play sound effects checked and no AudioContext, and Settings holds neither the switch nor the bells; the first real click starts output; buying and placing a train each play `vehiclePurchase.wav` once at lead 0; with the whole world in view (zoom 0.5) and the clock running, `train.wav` (lead 0 only) and `construction.wav` (leads 0–800 ms) play for a building railway accessory; unchecking Play sound effects in Music & sound effects saves `{"effects":false,"volume":1}` at once and silences 240 minutes; checking it resumes sound; panned far away, 240 minutes pass with no request; corrupt storage falls back to on across a reload. **JA Observer:** its own click starts sound, it hears construction and trains but never the Owner's purchase, keeps playing while the Owner is off, and its Music & sound effects item reads 音楽・効果音 with 効果音を鳴らす checked. Attaches `sound-effects-plays.json` and panel captures on and off. No audible-fidelity claim. |
| `music.spec.ts` | BGM (canonical; owner decision 15 December 2026, Music & sound effects panel by owner direction the same day). A Chromium witness of music sources (buffers over 10 s) with their loop settings. Opted in with `test.use({ music: true })`: every other context starts with None (`fixtures.ts`). **EN Owner:** the default is Ambient, and no AudioContext exists before a click; the Game menu has one Music & sound effects item and no switch; the panel offers None, Ambient and Choose track, a drop-down of Pioneers, Housing Boom and Metropolis, and no recording help text. Choose track loops 開拓 (loop 0.1–24.1 s, started at 0.1 s) with its composer below; the music volume is saved at once; Metropolis from the drop-down loops 117.708 s; Ambient loops its chosen piece for a timed run; None stops; picking from the drop-down returns to Choose track. The Sound effects section has the switch (off in test contexts), an effects volume saved with the switch, and the six departure bells. A reload remembers the choices and waits for a real click. **JA Observer:** its own silence, Japanese choices, 後援者Ａさん as composer, 効果音を鳴らす and 効果音の音量. Attaches EN and JA panel captures. No audible-fidelity claim. |
| `messages.spec.ts` | P9-08 (prototype-regression world, opted in with `test.use({ newsTicker: true })`: every other context starts with Show news ticker off, `fixtures.ts`, because the ticker sits in the map's lower right corner). **EN desktop Owner** with an installed clock: the ticker sits left of the zoom buttons, unlabelled and 600 px wide at 1280 px; a blocked track gives the status line with the error class and cue, still shown at 2.9 s and cleared by 3.6 s, while the ticker keeps it; two rejections give a two-line, newest-first, read-only log opening upward, closed by Escape with focus back on the ticker, and the open log has no buttons; Show a message box disables the display time, persists, and its alert card survives 12 s until dismissed; 1 s status time clears by 1.6 s; a synthetic window error twice is one persistent card, and a synthetic AbortError rejection is ignored; its Details shows the message, stack, build, protocol 18, content set, world, role, the earlier rejection and the steps prompt, Copy details matches the clipboard, and OK returns focus to Details; Show news ticker off survives a reload and corrupt storage falls back per field. **JA 390 px touch:** the control row fits, the ticker is ≥44 px, a client error reads 予期しないエラーが発生しました：probe in its card and the ticker, the log opens on screen with tap, and Settings shows エラーメッセージの表示方法 and 3秒. Captures `messages-en-desktop-status.png`, `messages-en-desktop-box.png` and `messages-ja-narrow.png`. |
| `map-overview.spec.ts` | P9-07, opted in with `test.use({ minimap: true })`: every other context starts with Show minimap off (`fixtures.ts`), because the minimap covers the map's lower right corner. Runs on the gameplay-built fleet world (`fleet-information-v16`). **EN desktop Owner:** the minimap is open by default with a 63×48 plan (2W−1 × H); rail pixels sit in their flat colour; its viewport frame stays centred on the map camera at the water level, at canvas/zoom/16 columns. A click, a drag and zoom move it. Home, ArrowRight and Shift+ArrowDown step it with the polite announcement. Follow train re-frames through moves, and a minimap click releases it. View → Train tracking opens the Train information panel (P9-03-A14). The folded-map button collapses the minimap. Show minimap off hides it across a reload; corrupt storage falls back to on. **JA 390 px touch Observer:** collapsed behind a ≥44 px button; tap to open and to centre; its switch stays independent of the Owner. **Reconnection:** a dropped session socket keeps the followed train; after reconnecting, the camera and map focus are kept and following resumes. Captures `map-overview-en-desktop.png` and `map-overview-ja-narrow-observer.png`. |
| `train-strip.spec.ts` | STRETCH-TRAIN-STRIP, with `minimap: true`, on `fleet-information-v16` and the same world with 40 more trains in two groups. **EN desktop Owner:** one button per train above the minimap with its state in the name; choosing one rings it on the minimap without moving the map or the buttons, and the ring follows the train; follow, information, double click to follow (an unplaced train is only chosen), arrow keys and Escape; a replacement world keeps no choice; the large fleet scrolls beside its scroll bar; Display train control strip sits under Show minimap, is disabled with it and survives a reload. **JA 390 px touch Observer:** 44 px targets, three to a row beside the scroll bar, tap to choose, follow, and double tap to follow. **Two peers:** purchase, placement, withdrawal and sale update entries, numbers, ring, choice and following with nothing stale. **Reconnection:** the strip leaves with the session socket and returns with the same choice and followed train. |
| `scroll-frame.spec.ts` | The shared scroll bar (`ScrollFrame.svelte`) at EN desktop and JA 390 px touch: the building catalog, its category tree, the share list and the news log each show a bar in its own column while their content is taller than the frame, and none when it fits. Wheel, thumb drag, track click and the wheel over the bar scroll the frame; the thumb reaches both ends and focus stays put. The train description gains and loses its bar as the selected train changes. |
| `weather.spec.ts` | STRETCH-WEATHER: programmatic Canvas 2D rain streaks and drifting snowflakes over WebGL2/Canvas2D map rendering. EN desktop Owner on `economy-v16.json` with authoritative Rain and Snow saves (Spring Day/Night, Winter Day/Night), verifying `View → Display → Weather effects` (`Changing weather` / `Always sunny` / `Always rainy` / `Always snowy`) overrides visuals locally across reload while keeping the HUD indicator and simulation active; JA reduced-motion Observer verifies calm static precipitation, localized HUD label, and local Display override; URL preview override (`?weather=rain\|snow\|clear`). On both renderers, per-frame brightness shows that the daytime rain shade changes together with the day/night artwork, with no bright flash at nightfall. Captures `weather-rain-day.png`, `weather-rain-night.png`, `weather-snow-winter-day.png`, and `weather-snow-winter-night.png`. |
| `map-view-options.spec.ts` | P9-06 EN desktop Owner on the canonical terrain world (`terrain-v14`), then an empty 30×42 world, with a JA 390 px touch Observer: the Display panel Height cut slider labelled None/Surface/±n (JA なし/地表); Shift+wheel by `deltaY`, by Chromium's `deltaX` and by a real Shift+wheel steps one level per event without zooming, while the plain wheel zooms; Alt+`-`/`=`/`+` step the cut, plain `-` zooms and Ctrl+`-` is left to the browser; Track-tool drags pan ×1, ×2 (Shift), ×4 (Ctrl+Shift) and with the right button, with the context menu suppressed; in Inspect a drag within 5 px clicks, a 30 px drag pans without picking and a drag out and back clicks with the view left panned; Show trees (checked by default) unchecked removes exactly the two tree operations at cut 2 and checked restores them; no drawing-range switch is offered (P9-06-A07); choices survive reload, an invalid field falls back to off and an earlier version's `boundingBoxes` field is ignored; the Observer's JA switch fits 390 px and its choices never reach the Owner. A second test loads `station-controller-v16.json` and checks that Show passengers is on by default, removes and returns the silhouettes on the platforms, and is kept over a reload. |
| `appearance.spec.ts` | P9-05 EN desktop Owner with a JA 390 px touch Observer on the committed mixed world (`mixed-v14.json`) paused at Y1-05-31 17:58: the Display panel's Day and night (Follow clock / Always day / Always night; JA 昼と夜/常に昼/常に夜) and Season (Follow calendar / Always spring–winter) choices default to Follow; Follow clock shows day at 17:59 and night at exactly 18:00 in both browsers; the Owner's forced choice redraws only its own map and changes no revision or tick; the Observer chooses independently; choices survive a reload and an invalid or corrupt stored value falls back to Follow per field; from June 1 00:00 Follow calendar keeps spring art until the 06:00 repaint (P9-D016) while a reload repaints at once, and the open building catalog's previews redraw with the map. P9-05-A07: the game time opens the day/night sub-panel (three buttons, one pressed, open until Escape), which shares the stored choice with the Display panel select and changes no world state. |
| `clock.spec.ts` | P9-04 EN desktop Owner with a JA 390 px touch Operator, then Observer, on the gameplay-built moving ring (`tests/helpers/moving-fleet-v16.json`): the Time button toggles the shared clock and its drop-down lists 一時停止, the two viewing presets, ゆっくり, 普通, 高速 and 最高速 in that order with exactly one checked item (一時停止 while paused, else the running speed); keyboard arrows/End/Escape with focus return; Fastest from the keyboard sets 8× and resumes the clock, peers see it, and simulated time runs near 160 minutes per second; Slow/Normal/Fast measure 0.5×/1×/2×; the rate survives pause and resume; the JA status clock equals ExAV's `Time.displayString`; the Operator may only pause and resume at the confirmed rate (44 px items inside 390 px); the Observer's controls are disabled; replacing the world starts at Normal. Captures `clock-menu-en-desktop.png` and `clock-menu-ja-narrow-operator.png`. |
| `menus.spec.ts` | P9-03 EN desktop Owner and JA narrow touch Observer on the committed P8-12 bank world (`bank-v16.json`): the four launchers (Game with File/Settings/Help, View, Railway, Construction with Road/Construction) over ExAV's seven menus, with items in the order recorded in `doc/parity/workflow-delivery.json`, one menu per launcher, Left/Right between menus and no command-bar overflow in EN/JA at 1,100 px; every source toolbar task opens the same tool strip task from its menu item, and menu items open (never toggle off) an active task; footbridge, ground cover, land trading, terrain scopes, speed-limit sections and the three Trains pages open in their source mode; panel items; no icons in the menu (P9-D018); Ctrl+M focuses the map from a panel field; keyboard Home/End/Escape; for the Observer the Menu list opens each launcher's menu with Back, every item fits the 390 px menu at 44 px, tasks are disabled and panels open by touch; Ctrl+Q leaves the game for the Observer while the Owner stays connected. |
| `game-toolbar.spec.ts` (tool strip) | P9-03-A11/A12: the tool strip buttons in order, found by their `data-strip` names. The Trains button (EN and JA, 1280 and 390 px) opens Train placement and a toolbar of the three Trains pages (`data-fleet-tab`); a choice opens its page and closes the toolbar, the button brings the toolbar back over the panel and then closes both, and Escape closes the toolbar before the panel; it also works by keyboard. A group's button opens its first task and a toolbar of the group's tasks, choosing one closes the toolbar, and the button returns to Inspect; letters open an exact task with its group pressed; the toolbar works by keyboard. Other specs open a task with `openTask` (its group's button, then the task in the toolbar) and check it with `expectTask` (the map's `data-tool`). |
| `bank.spec.ts` | P8-12 EN desktop Owner, JA narrow touch Operator and EN Observer on the `BankCounterWindowTests` world (committed `bank-v16.json` with its open and closed counter quotes): exact bankbook rows and columns on every peer, keyboard tabs, the counter opened from the bankbook, Observer UI and `notAuthorized`, an EN five-year loan reviewed with term/rate/interest/due amount that makes the JA Operator's MAX review stale (held quote `staleRevision`), the limit clamp and an unclamped `operationUnavailable`, a JA 25% three-year deposit and the all-funds clamp, an EN two-loan repayment in list order with Escape/Cancel booking nothing (ECON-D035 totals), cancel now and at maturity, the 30-day loan warning on every peer with local dismissal, closing time withdrawing an open review with the next opening on every peer, and a checkpoint restart that reopens exactly without re-announcing the warning. STRETCH-STEPPED-INPUT: the amounts step by keyboard, click and hold (EN) and by touch at 360 px (JA), within their limits, with the longest amounts unclipped in both languages and no command sent. |
| `registered-contributions.spec.ts` | P8-22 EN desktop Owner and JA narrow touch Observer on the `RegisteredBookingTests` bookings world (committed `registered-bookings-v16.json`: the P7-29 city after a P5 resale, three days of service and removals). Both read the Rail, Road and Subsidiaries lines the closure record predicts from source genres. Every panel and tool of an implemented route opens for the Owner in EN at 1280 px and JA at 390 px. For the Observer the panels open and construction tools are disabled. |
| `economy-multiplayer.spec.ts` | P8-24 EN desktop Owner, JA narrow touch Operator and EN Observer on the committed P8-12 bank world (`bank-v16.json`, clock never advanced). The Operator's held borrow review is withdrawn by its own trade; the Owner's bankruptcy-rule draft survives that trade and applies once; Operator and Observer rule/borrow commands are `notAuthorized`; an Owner borrow whose acknowledgement is lost after acceptance is unresolved, booked once, its identical receipt returns the original acceptance and a new request is `staleRevision`; the Operator and a cold Observer read the same four loans; world replacement restores the baseline bank and rule, withdraws the counter and fences the old receipt (`staleEpoch`). No steps or timing. |
| `economy-continuation.spec.ts` | P8-25 EN desktop Owner and JA narrow touch Observer on two generated `economyContinuation` scenes of the P8-23 integrated city (`EconomyContinuationTests`): the minute before the stadium's first game (19:00, audience returning an hour later) and before the April 1 fiscal year end, the event minute and the uninterrupted hour after it. Per scene: baseline replacement; both peers read the save's cash from the sales report; backup to a slot with an exact download; (first scene) corrupt, incompatible, broken deposit-timer, dangling stadium owner, bad stock-event-date and missing-economy-timer uploads and an oversized file rejected with the world kept; the event minute stepped and exact after a graceful restart; a checkpoint, two lost minutes, SIGKILL, recovery at or after the checkpoint and replay to the exact hour; the backup restored and the event minute replayed. |
| `integrated-economy.spec.ts` | P8-23 EN desktop Owner and JA narrow touch Observer on the generated `integratedEconomy` saves of `IntegratedEconomyScenarioTests` (the P7-29 city with a stadium, bank instruments, holdings and subsidiary trades at Y1-03-31 23:59, one minute later and at Y1-04-10 12:00). Both read the independent `doc/parity/economy-integrated-scenario.json`: per-genre this-year totals and cash, the balance sheet, then a shell Step across April 1 moves every genre's year into last year and the live world equals the production April save. At the horizon both read the bankbook, the stock holdings and the stadium's season record and recent results (Inspect on the map). |
| `balance-sheet.spec.ts` | P8-21 EN desktop Owner and JA narrow touch Observer on the `BalanceSheetTests` mixed economy (committed `balance-sheet-v16.json`, Monday 12:59, and its `.stepped.json`). Both peers read the independent `doc/parity/economy-balance-sheet.json` sheet: every line's label, count and amount, both totals and the net position, with no command offered. A shell Step across the 13:00 stock update moves the stocks line, the totals and the net on both peers. The sales report's Borrowings and Funds equal the sheet's loans and funds. Escape closes the panel. |
| `subsidiary-market.spec.ts` | P8-10 EN desktop Owner, JA narrow touch Operator and EN Observer on the `SubsidiaryMarketWindowTests` world (committed `subsidiary-market-v16.json` with its before/after-Step lists): exact 自社/他社 rows and columns for every role, keyboard mode switch, local Go to, Observer UI and server refusal, an Owner review made stale by the Operator's JA purchase with the held quote refused `staleRevision`, live lists on all peers, an EN sale with Escape/Cancel booking nothing and one Subsidiaries receipt, inspector subsidiary status/valuation (including the half owner), a shell Step listing company 3 everywhere, and a checkpoint restart reopening exactly. |
| `stadium.spec.ts` | P8-17 EN desktop Owner, JA narrow touch Operator and EN Observer on the `StadiumConstructionTests` worlds (committed `stadium-v16.json`, its `.site.json` and `.snapshot.json`): the Soccer stadium tool's facts, an occupied site refused and a free site reviewed at ¥0 (charged at completion, 120 cells) and built; Observer button disabled and command `notAuthorized`; the production site one minute before completion stepped to the oracle snapshot with ¥330,000,000 booked and station demand 0 → 10 on both peers; a JA touch pick of the stadium sprite, a ¥30,000,000 removal review and removal with no state, callbacks or listener left (demand 0); save reopen and checkpoint restart exact. |
| `stadium-service.spec.ts` | P8-20 EN desktop Owner and JA narrow touch Observer on two `StadiumServiceTests` production saves (committed `stadium-service-v16.json`, one minute before game 1's +1 h phase, and `.game2.json`, one minute before game 2's pre-rise departure), stepped minute by minute against the independent `doc/parity/economy-stadium-service.json` (both stations' counters, train passengers and origin, fares at every record row). Station A's demand 10 → 8,292 → 10 and 10 → 9,752 → 10; packed 594 (150%) departures on the Observer's train information; the crowd alighting at A after the west-end reversal and at B (¥11,404,800); average boarded and the sales report's Railway sales for the day; the help text naming the stadium; a save taken with the crowd aboard reopened and stepped to +3 h byte-identically; last-week-per-day logs read by development equal the record. |
| `stadium-properties.spec.ts` | P8-19 EN desktop Owner, JA narrow touch Operator and EN Observer on the `StadiumPropertiesTests` world (committed `stadium-properties-v16.json`, a real stadium one minute before its third game, and its `.snapshot.json`): Inspect picks the stadium sprite and opens its properties in source order (unnamed shows Soccer stadium/サッカースタジアム; recent results with month/day, opponent, score and attendance; upcoming games; strength, popularity and the season record in EN and the JA source wording); Observer read-only and its `renameStadium` `notAuthorized`. The Owner drafts both names and reviews PR, one Step plays the game to the oracle snapshot (owner revision advanced) and the drafts and review survive; PR books ¥10,000,000 (28 → 38) and OK applies the trimmed names on both peers. The Operator's draft from the unnamed stadium is stale until Cancel, then renames the team; a raw rename on the superseded names is `staleRevision`; the Operator reinforces (26 → 36). Save reopen is exact and keeps the names. |
| `stock-market.spec.ts` | P8-16 EN desktop Owner, JA narrow touch Operator and EN Observer on the `StockMarketWindowTests` worlds (committed `stock-market-v16.json`, its `.night.json` and `.expected.json`): the panel's three pages, their View items and the units kept across them; holdings with exact columns and totals and 取引窓口; the market list in ID order and sorted by price, whole-row selection, unit steps, the chart, trade tabs and securities logo in ExAV's places, chart (monthly, table) and news on every peer; Observer UI and `notAuthorized`; an EN buy with fee and total before Confirm whose price impact stales the JA Operator's MAX review (held quote `staleRevision`); the sell clamp and an unclamped `operationUnavailable`; a JA sale; Escape/Cancel booking nothing; the 17:00 close withdrawing a review with the next opening on every peer and a server refusal (ECON-D038); checkpoint restart; then the night world, where one Step's news names the held company: one EN/JA notice per peer, local dismissal, the news link and no repeat after reload (ECON-D039). |
| `bankruptcy.spec.ts` | P8-08 EN desktop Owner, EN Operator and JA narrow touch Observer on the P8-05 economy fixture with funds replayed down to 5,000,000. Source defaults; owner-only radios; Operator and unoffered commands refused. The Owner applies 10^11 and peers follow. Stale draft until Cancel; the draft survives closing Settings. An Operator stadium reinforce books exactly one 10^11 top-up with one notice per peer (exact EN text, JA source message, visible above the narrow sheet); dismissal is local. A per-browser message flag; a replaced world at 10^12; restart reopens the accounts exactly without re-announcing. Hard bankruptcy: the Owner clears Continue game after bankruptcy, a payment beyond the funds shows Game Over to the Owner and a JA narrow Observer (no Load game or New world), Escape and a reload do not get around it, closing Saves brings it back, loading a slot ends it for both, closing New world brings it back, creating a world ends it for both, and Leave game leaves. |
| `default-bell.spec.ts` | The world's default departure bell (owner request 25 December 2026): EN desktop Owner, EN Operator and JA narrow touch Observer on `mixed-v16.json`. The Owner picks bells with trusted type-ahead (it keeps the focus) and each pick applies at once, reaches the peers and survives closing the panel, a reload and a server restart; the others see the bell disabled with the owner-only note, and an Operator command is refused. |
| `world-info.spec.ts` | The world's name, author and description (owner request 31 December 2026): EN desktop Owner and JA narrow touch Observer. A new world takes the default name and the login name as its author; the Owner edits all three texts in Game → World information and the Observer reads them live; a change made meanwhile is refused, not overwritten; the saved slot's details show them; an Operator command is refused; Tab stays in the dialog. Below the texts, the map's size and object counts are right for a new world and for `stations-v16.json`. The save list: checkpoint first or its placeholder, no slots at first, new slots at the end, and Save/Load/Delete only for a selected save; Delete asks first, and never applies to the checkpoint. |
| `account-history.spec.ts` | P8-07 EN desktop Owner and JA narrow touch Observer on a railway world carrying P8-02 `recorder-april-first` as railway sales and mirrored subsidiary expenses at Y2-03-31 23:59: both histories equal the 23:00 snapshot, then one shell Step over midnight, the March month end and April 1 makes every mode equal the April 1 snapshot. Launchers, Back/Escape focus, JA keyboard radios, all five categories, observer reconnect and checkpoint restart. |
| `account-summary.spec.ts` | P8-06 EN desktop Owner and JA narrow touch Observer on a railway world carrying P8-02 `report-balance`'s April bookings: one shell Step over midnight and the April month end makes every period exact, with all five categories, the source layout, JA keyboard tabs and checkpoint restart. On the economy fixture, borrowings show the bank total and an Owner `investStadium` refreshes both peers. |
| `mixed-city.spec.ts` | P7-29 EN desktop Owner and JA narrow touch Observer on a commands-built mixed city one minute before seeded development: exact site and completion states, real map picks of the site and building, station service and demand, Run/Pause/Step, save/reopen and backend restart. Uses `MixedCityScenarioTests` fixtures. |
| `city-multiplayer.spec.ts` | P7-30 EN desktop Owner and JA narrow touch Operator/Observer on the P7-29 mixed city: an Owner settings draft survives the Operator's shared development step and keeps camera/canvas; a lost Apply acknowledgement shows an unresolved outcome without replay, the identical receipt returns the original acceptance and a new request is stale; Operator and rejoined Observer writes are denied; cold rejoin converges exactly; world replacement discards the draft and fences the old epoch. Uses `MixedCityScenarioTests` fixtures. |
| `city-continuation.spec.ts` | P7-31 EN desktop Owner and JA narrow touch Observer on the P7-29 mixed city: byte-exact backup slot and download, rejected truncated/missing-pack/broken-producer/heat-timer/oversized uploads, graceful SIGTERM restart at the development build minute, SIGKILL crash recovered from the last checkpoint and replayed to the uninterrupted hour, and independent backup restore. Uses `MixedCityContinuationTests` fixtures. |
| `ricefield.spec.ts` | P7-18 EN keyboard/JA phone touch both source styles, cancellation, paid rectangle art, ordered double charges, real providers, exact peers/reopen/checkpoint restart and free removal. Uses focused `RiceFieldTests` fixtures and shared session checkpoints. |
| `forest.spec.ts` | P7-17 EN keyboard/JA phone touch paid planting, authored catalog treatments, cancellation, owned replanting, actual forest picks, peers, free removal and exact reopen/checkpoint restart. Uses focused `ForestConstructionTests` fixtures. |
| `city-heat.spec.ts` | P7-06 EN/JA peers receive production Single heat diffusion, enforce Observer authority, replay receipts without duplicate effects, and preserve buffers/relative timer through save/reopen and checkpoint restart. |
| `station-cross-tool.spec.ts` | P6-24 EN desktop/DPR1 and JA narrow touch/DPR2 station terrain protection, source-legal poles on occupied platform rail, passage quotes retained across pole edits and clock steps, cosmetic passage edits, lost acknowledgements, idempotent receipt retries, stale/Observer rejection, demo/live gating and retained canvas. Cold join holds station art and live state independently. |
| `station-information.spec.ts` | P6-23 EN/JA keyboard/narrow touch sorted stable-ID list, picked information, actual demand/waiting and source averages, Pass/forwarding/current stop indices, peer rename drafts, local labels, midnight exact reopen, removal/disconnection and authenticated Observer query fences and timestamped live reads with delayed network responses |
| `station-controller.spec.ts` | P6-22 EN/JA desktop/narrow touch picked station and multiple platform TAT keys, independent station settings, legacy companion preview/append/export, live inherited controller reassignment, real waits/pass-through, exact peers/save/checkpoint replay and peer host removal/rebuild/chained reconnection. Uses committed domain-generated `station-controller-v16.json`. |
| `station-yard.spec.ts` | P6-19 constructed host/platform, real purchased stock, Simple wait and packed boarding/cost/occupancy publication, EN/JA Observer peer, duplicate receipt, exact reopen and process checkpoint restart. The selected run automatically generates and validates all three yard inputs through `StationYardStopTests`. |
| `station-transport.spec.ts` | EN/JA peers, controlled providers, aligned hourly decay, midnight import/export/train-log rotation, relative platform upkeep, duplicate receipts, save/reopen and actual checkpoint process restart |
| `placement-ghosts.spec.ts` | EN desktop Owner on an empty 30×42 world: slope, track, garage, signal, pole, speed limit, railside object, bridge, land purchase and ground cover each show their translucent art under a mouse before the click, and drop it after the build; ghost and built screenshots in the evidence directory |
| `thin-platform.spec.ts` | EN/JA slim roofed/unroofed ground/elevated/underground construction, exact roof-run ghosts and cuts, touch/map rail attachment, removal/restoration, peers, roles, stale/cancel/replacement fences and checkpoint restart |
| `session-lifecycle.spec.ts` | Connection gate, sign-in, asset readiness, disconnect/rejoin, leave and revoked access |
| `station-editing.spec.ts` | Unsaved drafts, focus traps, retargeting, stale revisions and interrupted edits |
| `ui-preferences.spec.ts` | Color scheme persistence, fallback, contrast and canvas preservation |
| `responsive-layout.spec.ts` | Viewport sizes, Japanese panels, scrolling, touch targets, enlarged text and viewport emulation |
| `keyboard-controls.spec.ts` | Toolbar/menu navigation, native editing, focus, Escape layers and command feedback |
| `map.spec.ts`, `map-panning.spec.ts` | Map shortcuts, panning, picking, camera, DPR, world replacement and absence of driving input |
| `shell.spec.ts` | Integrated inspector, clock and track confirmation/cancellation workflows |
| `multiplayer.spec.ts` | Shared state, authority, sign-out and independent participant UI state |
| `persistence.spec.ts` | Save availability, replacement confirmation and recovery |
| `fleet-continuation.spec.ts` | EN/JA slot/download/rejected fleet uploads, reconnect, actual process checkpoint restart and exact uninterrupted-run oracle; the selected run automatically generates the P5-27 input and uninterrupted-run oracle. Optional `FREETRAIN_ONLINE_TEST_CONTAINER_IMAGE` repeats against a Linux runtime. |
| `train-information.spec.ts` | Nested train information, local labels/framing/follow, Outside/reversal/withdrawal/sale lifecycle, seven color templates/pixel oracles, XML, retained drafts, shared apply, Observer peers and checkpoint reopen |
| `fleet-controller-manager.spec.ts`, `fleet-groups.spec.ts` | Shared timetable controller/group editing, assignment, peer conflicts, durable reopen and absence of manual driving controls/packets |
| `fleet-deployment.spec.ts` | Real EN/JA ramp purchase/place/run/inspect/withdraw/replace, the placement hint and pointer outline, immediate map clicks and developer coordinates, withdrawal of the selected train, reversal by a second click, the white direction arrow, refusals, replay, two peers, exact reopen and backend checkpoint restart; JA 390×844/200% text, one action at a time and Observer/draft guards |
| `fleet-trading.spec.ts` | Real EN/JA purchase at the inline price, sorted company/type filters, day/night train preview, rename, confirmed resale at the inline price, replay, two peers, Observer/unavailable states, draft/focus safety and 390×844/200% text |
| `fleet-persistence.spec.ts` | Save10 inventory/revenue, two-peer moving-consist art/picking/occupancy/booking publication, retained canvas/assets, exact HTTP reopen and reconnect; the selected run generates Outside, timing and moving inputs through focused `FleetMovementTests` |
| `train-rendering.spec.ts` | All eight bundled car recipes against independent poses and actual PNG pixels/alpha picks in eight seasonal/light variants; infrastructure overlap contacts, hidden tunnel movement and local/full redraw identity |

Routine fleet controller-manager, group, rule-file and reconciliation matrices run
EN desktop and JA narrow/touch with 200% text. The EN narrow and JA desktop
cross-pairs carry `@extended` and run with `playwright.extended.config.ts`.
Both locale-switch directions remain in routine reconciliation coverage.
Station-family construction/reopen covers all 35 definitions in EN, one
representative in JA narrow/touch, and all 35 JA definitions under `@extended`.
The catalog unit test retains all 35 footprints and both locale name variants.

Failed-leave retry feedback belongs to `session-lifecycle.spec.ts`; Japanese
station-name Tab focus belongs to `keyboard-controls.spec.ts`. Hidden-tab shared
time remains in `multiplayer.spec.ts`. Prototype train selection checks for
absent driving controls; `fleet-controller-manager.spec.ts` owns the browser
forbidden driving-key/packet matrix.

Construction and terrain suites retain their existing functional names.
`browser-helpers.ts` holds shared interaction and world fixtures;
`layout-helpers.ts` holds viewport checks. Helpers do not register tests or hooks.
`rendering-harnesses.ts` prebuilds each selected production-renderer harness
once through the pinned Vite API before workers start. Run-owned bundles are
read into isolated page routes and removed at teardown; they are absent from
`web/dist`. Editor runs without case selection prepare all five harness entries.
`transport-helpers.ts` shares compatibility URLs, authentication, preview capture,
a paused canonical scene and deliberate response holds. `sessions` owns receipt
correlation, save replacement and checkpoint restart. Feature actions and assertions stay in their specs.

The station construction peer witness retains real EN/JA decoder publication;
`StationBuildingSessionTests` and `StationBuildingConstructionTests` own its
arithmetic, timers, authorization, stale-command and receipt replay matrices.
`WorldCreationHttpTests` owns empty/generated endpoint rejection fences.
`RandomTests` and `SpatialEntityTests` own malformed random/graph matrices;
`reference-world.spec.ts` keeps file-picker feedback, confirmation gating and
state-preservation representatives.

## Running the tests

You need the [toolchain](../../../doc/developer/development.md#toolchain) and Chromium:

```sh
cd web
deno task install:browser
deno task test:browser
```

To run one category against a current build:

```sh
deno task test:browser:run station-editing.spec.ts
```

| Task (from `web/`) | Scope |
| --- | --- |
| `deno task test:browser` | Builds, then runs the default regressions, with representative content and language/direction lifecycles |
| `deno task test:browser:run` | The same tests against a build you already have; accepts Playwright filters and `--workers` |
| `deno task test:browser:smoke` | Builds, then runs the `@smoke` cases: one per critical workflow, without generated fixtures. This is what CI runs |
| `deno task test:browser:extended` | Builds, then runs the default tests, every recipe variant and the full EN/JA and direction matrices; excludes `@performance` |
| `deno task test:browser:performance` | Builds, then runs only the publication and large-world tests, with one worker |
| `deno task test:browser:continuation` | Builds, generates the gameplay network with .NET tests, then runs the mixed-network continuations |
| `deno task test:browser:station-continuation` | Builds, then runs the generated station continuations |
| `deno task test:browser:all` | Extended, then the mixed-network continuation. Excludes performance, optional content and capacity |
| `deno task test:browser:publication` | Opt-in benchmark over TLS and shaped connections. See [its guide](../browser-publication/README.md) |

Which one to run:

- **Interface and gameplay changes:** the specs for the area, or `test:browser`.
- **Changes to art, content generation, recipes or shared rendering:** `test:browser:extended`.
  It sweeps every bundled recipe in every season and light.
- **Changes to shared construction or transport:** `test:browser:continuation`.
- **Before a release:** `test:browser:all`.

CI runs only the smoke tests, so run the others locally before merging changes in their areas.
Keep smoke cases fast, reliable and free of C#-generated fixtures, and tag a new one only when
nothing else covers a critical workflow.

Capacity and optional-content tests need separately prepared inputs and their own
`playwright.*.config.ts` files.

### How a run works

- Two workers run by default. Each has its own server, preview server and temporary save
  directory, and each case starts a fresh server.
- The tests use Release server builds. For a development build, build the server with
  `-c Debug` and set `FREETRAIN_ONLINE_TEST_SERVER_CONFIGURATION=Debug`.
- Workers choose free loopback ports. To choose them yourself, set
  `FREETRAIN_ONLINE_TEST_SERVER_PORT` and `FREETRAIN_ONLINE_TEST_WEB_PORT`. Each worker takes
  four ports from each number up.
- Every spec has one owner in `spec-ownership.ts`. A spec that is missing there, or listed
  twice, stops the run.
- A run fails on skipped tests and on tests that pass only after a retry.
- Each run writes to a new `tmp/browser-run-*` directory. Set `FREETRAIN_BROWSER_ARTIFACT_ROOT`
  to a unique absolute path to choose it, and use a different one for each run you want to keep.
  It holds `report.json`, `timings/`, `test-results/` with failure traces, and `evidence/`.

The gallery sweeps check that images decode, recipes render and nothing reports an error. They
do not compare every object with an approved picture, so look at new art yourself.

To compare stability or speed, run the same selection three times with new directories and no
retries, and report build, setup and browser time separately.

### Generated fixtures

`generated-fixtures.ts` records producer filters, consumers and every required
companion file. Global setup discovers the selected cases with Playwright's own
`--list` filters, generates only their fixture families in a fresh temporary
directory, validates the outputs, and removes them after the run.
Editor/test-server runs without CLI case filters prepare the families allowed
by their configured projects instead. Generated
`FREETRAIN_*_OUTPUT` paths are managed by setup; manual exports are unnecessary.
Departure bell inputs come from `Generate_real_selected_bell_departure_fixtures`
in `StationDepartureBellTests`. Missing outputs fail setup rather than skipping.
The default required-tests reporter also fails otherwise-green skipped runs.
Optional-content and capacity suites retain their explicit configurations.

Layout, preference and map measurements are written beneath the current
`FREETRAIN_ONLINE_BROWSER_EVIDENCE` directory in functional subdirectories.
Historical UX acceptance documents retain their original phase labels.

### Fleet capacity (P5-28)

`playwright.fleet-capacity.config.ts` is an opt-in, sequential measurement suite.
Generate the five accepted scenes with the focused `FleetCapacityTests` first,
then build the client and run that configuration. It measures legal purchased /
deployed stock, local and injected 100ms RTT feedback, running/paused resources,
peer join, named save and process restart. It does not run in the default browser
projects. See [method, reproduction and qualifications](../../../doc/parity/parity-fleet-capacity.md).

### Failure evidence and bounded comparisons

The default required configurations write `summary.json`, the complete Playwright
`report.json`, and per-test evidence below the printed `Browser artifacts` root.
Each failure gets at most 50 console lines, including source and attachment
references. `errors/*` retains complete original errors and an attachment manifest;
the JSON report retains the original errors too. Skipped required cases and passes
that depend on retries still fail the run.
The final stdout summary shows passed, failed and skipped test counts and lists
failed test titles with their project and file. Timeouts and interruptions count
as failures; retries update the same test's final outcome instead of inflating
the counts. Runner errors are counted separately.

The summary and failure attachment manifests reference files instead of embedding
binary Buffer arrays. Attachments supplied as in-memory bodies are saved under
`attachments/` with their byte count in the index; their complete bytes remain
available, and the standard Playwright JSON report is unchanged.

`assertions.ts` exports `assertCanonicalState(actual, expected, context)`,
`assertJSONSave(actualData, expectedData, context)`, and
`assertSaveBytes(actualBytes, expectedBytes, context)`. Supply `{ phase, peer }`;
state envelopes provide epoch/revision/tick, or pass those fields in the context
when comparing a subtree. Compare after explicit convergence. These assertions
throw immediately; repeatedly calling them inside a poll would create evidence
for each unsuccessful poll. They inspect all values and retain array ordering.
Only diagnostic samples are bounded. Full state values are attached as text,
JSON saves as JSON, and exact save bytes as binary. Byte failures include SHA-256
hashes and their first differing offset; structural JSON diagnosis never permits
different bytes to pass. `evidencePath(test.info(), label, extension)` gives
repeated screenshots/details distinct per-test names.

Managed primary and peer pages record console/page errors, failed requests,
HTTP error responses, socket closes, and protocol metadata. On failure,
`browser-timeline.ndjson` holds the timeline, `recent-browser-events.json` keeps the
last 200 events, and `protocol-payloads.ndjson` holds full intercepted frames (binary frames use base64).
This is diagnostic evidence, not a canonical-state observer or proof of client
application. Browser-side socket-close listeners also cover routed connections
without changing their close forwarding. Successful cases discard these browser
payload files. Playwright retains failed screenshots and traces for all contexts,
including peer contexts closed in `finally` before the error reaches the runner.
The recorder also closes peer contexts a spec leaves open before finishing its
evidence, preventing their events from leaking into a subsequent test.

Before creating contexts for the next case, the harness removes the previous
case's raw trace scratch from that worker's `.playwright-artifacts-N/traces/`
directory. Playwright 1.64.1 otherwise keeps these raw recordings and resources
until worker exit, even when a passing trace archive is discarded. This bounds
scratch usage to the current cases across active workers rather than the whole
suite. Retained failure `trace.zip` files are separate and preserved. Cleanup is
skipped if a browser context is still open or live tracing is enabled. The storage
acceptance cases verify the pinned Playwright layout using two passing cases in
the same worker; keep that check when upgrading Playwright. A single long case
can still produce a large trace and full protocol payload file.

`processes/worker-N/` retains backend and preview stdout/stderr in separate files
for every process start/restart, plus a lifecycle timeline. Per-test `processes/`
attachments contain log slices and `association.json` links to full worker logs.
The reporter also associates logs when worker setup fails before test fixtures
start. Run-owned originals retain worker teardown output. Optional/capacity configurations keep their own server ownership and time budgets
while sharing the diagnostic recorder and artifact policy.

To validate the diagnostics themselves, with Chromium installed and a current
client/server build, run from `web/`:

```sh
deno task test:browser:diagnostics
```

This opt-in harness uses `unzip` to inspect traces. It lives outside required
browser spec discovery. It checks twelve deliberate assertion failures across
two independent runs with two workers, plus managed setup, failed restart,
successful restart and teardown failures. It requires those child runs to fail
with the intended errors and verifies bounded output, full errors, two-page
screenshots/traces, process logs and distinct artifact paths. The parent command
passes only when those checks pass and prints its `acceptance.json` path.
Normal assertion/reporter regression checks run with `deno task test`.
The harness also verifies that passing cases reclaim raw trace scratch between
cases and that inline attachment bytes remain accessible through the summary.

### Session checkpoints, focused phases and local validation

Use the `sessions` fixture before navigating each primary/peer page. `ready()`
means the connection and presentation are available. After replacement, command,
step or restart, use `replaceSave`, `minute`, `checkpoint`, `converge` or
`restartCheckpoint`. These select one fixed paused publication and compare every
peer's reconstructed traffic, browser-applied state and rendered revision.
`assertCheckpoint(owner, select, expected, phase)` additionally checks an
independent fixture subtree. Keep fixture/save oracles separate from decoding.
`command()` waits for a fresh receipt even on request-ID replay; `actionReceipt()`
correlates a real UI command, including expected rejections. Session effects use
bounded event history and counters that survive reconnects. Mixed worlds may
contain independent fleet, station or geometry sections. Use
`requireMixedState(snapshot, 'fleet', 'queue')` when dereferencing those
sections; the helper preserves the entire graph for exact comparisons.

`waitForMapDraw(pageOrCanvas)` waits for reactive invalidation and the matching
ready draw, including resize/refinement, without forcing a draw. Use
`renderedTool`, `panMapBy` and `projectMapPoint` for exact picking targets. The
shared station picker retains per-test screenshots and coordinate evidence.
The ready-draw observation also tracks the rendered reduced-motion preference.
For a deliberately hidden map, use an explicit absence-observation window:
visibility suspends painting. Fixed absence/measurement windows remain explicit
in the specs.

The [migration inventory and coverage mapping](migration-inventory.md) lists
before/after observers, assertions, restarts and waits for every spec and records
the preserved locale/input/peer/persistence matrix. Each station/fleet continuation
combination has independently prepared `rejected uploads`, `slot and download`,
`reconnect` and `restart continuation` cases plus its `complete journey`.
Controller editing remains in the focused EN/JA mouse/touch P6-22 journeys.

From `web/`, build once and run the complete required suite locally:

```sh
deno task build
set -o pipefail
deno task test:browser:run --workers=1 --retries=0 2>&1 | tee ../tmp/browser-increment-3-local.log
```

One worker keeps resource use lower; use `--workers=2` for a separate isolation
check. Avoid running another browser suite concurrently. The complete suite may
take about 30 minutes. Focus a single boundary or repeat a case with:

```sh
deno task test:browser:run station-continuation.spec.ts --grep 'service ja reconnect' --workers=1 --retries=0 --repeat-each=3
deno task test:browser:run fleet-continuation.spec.ts --grep 'ja restart continuation' --workers=1 --retries=0
deno task test:browser:run station-controller.spec.ts --grep 'P6-22 ja' --workers=1 --retries=0
```

Every invocation prints a fresh `tmp/browser-run-*/` root. Inspect `summary.json`
first for status, individual cases, retries and attachments, then `report.json`
for full machine-readable results. Read `errors/*` and per-test
`error-context.md`, `browser-timeline.ndjson`, `recent-browser-events.json`,
`protocol-payloads.ndjson` and process association attachments for failures.
Run-owned `processes/worker-N/` and `processes/configuration/` logs include setup,
restart and teardown. Inspect a failed trace with the pinned Playwright CLI:

```sh
deno run -A npm:@playwright/test@1.64.1 show-trace /absolute/path/to/trace.zip
```

Optional/capacity configurations now use the same diagnostics and retain their
own server ownership, selection and budgets. Select them explicitly with
`--config playwright.optional.config.ts`, `playwright.capacity.config.ts`,
`playwright.railway-capacity.config.ts`, `playwright.fleet-capacity.config.ts`,
`playwright.station-capacity.config.ts`, `playwright.city-capacity.config.ts` (P7-32) or `playwright.economy-capacity.config.ts` (P8-26). Generate the documented capacity fixtures
first and retain the printed artifact root alongside measurement evidence.
`playwright.extended.config.ts` and the continuation tasks remain separate;
none of these opt-in selections is implied by a default-suite pass.

`deno task check:browser-tests` guards source authoring; it rejects local raw
latest decoders, old history adapters, heat reconstruction and unbounded
state/save comparisons. Raw routes require a nearby `transport-test:` rationale.
Dedicated fault injection and raw representation assertions remain supported.

### Incident-scale session publication

`deno task --cwd web test:browser:publication` is a separate opt-in suite for
the pinned 400×600 incident checkpoint, Release Docker/Caddy, and shaped
WebSocket sessions. See [setup, cases and evidence](../browser-publication/README.md).
