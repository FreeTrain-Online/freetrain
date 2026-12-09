**9 December 2026 — Menu tidy-up (P9-03-A14):** Menu items that duplicated another item or a panel fold into it, keeping every ExAV source id. Railway: Stations holds Footbridge, and one Speed limits item holds its three sections. Construction: Road construction holds Road accessories and Cars (decorative parked cars, an empty bundled catalog). City buildings holds Half-voxel buildings and Soccer stadium. Modify terrain holds Rectangle and Terraces, and Land and ground cover holds Ground cover and Land trading. View: Train information and Train tracking open a new Train information panel (selector, live details, Move and Follow train), which replaces the View panel's train section. Show electric poles and Height cut fold into Game → Settings → View, and Test train colors into Settings. View → Map is removed (one map view per page, P9-D007); Ctrl+M still focuses the map. The [menu record](web-parity-workflow-menus.md) lists them as folded or relocated. No simulation, protocol, save or content change.

**9 December 2026 — P9-15 English/Japanese localization closure:** All 809 remaining ExAV text candidates are [classified](web-parity-workflow-localization.md) key by key in a generated overlay: 49 presentation strings bound to reviewed EN/JA messages, 15 shown literally (About's lineage), 637 technical, 67 diagnostic and 41 with no port surface. A 46-term EN/JA glossary resolves MAN-O12 and the P0 proposals (Station list, Low/Medium/High, Forwarding, 30-day/12-month sales history, Bus/バス kept from the source) and fails the build if a label drifts. Fixed: 資金 Cash → Funds, speed-limit 高速 Fast → High, 車両購入/保有車両 → Buy trains/Owned trains, and the bank term choices splitting per letter at narrow widths. A new spec opens every panel family in EN and JA at 1280 and 360 px (80 captures). MAN-O12 narrowed to P9-HELP. No simulation, protocol, save or content change.

**8 December 2026 — P9-14 settings and options closure:** ExAV's ConfigDialog (ツール → オプション) is [closed](web-parity-workflow-settings.md). Game → Settings → Settings holds the message display (P9-08) and the bankruptcy rule (P8-08); the View panel holds the 全般 drawing options and the フォント tab as Station names and Train names groups: visibility, a generic family, a size in points limited to the FontDialog's 8–16, a colour and the black sample. Defaults are GlobalOptions' (stations on, 10 pt, white; trains off, 8 pt, yellow; poles on), checked against the P9-02 fixtures. Every presentation option is local per browser for every role, applies at once (no OK/Cancel) and shows an alert when the browser refuses to store it; electric poles are now kept. All 17 option fields and 31 ConfigDialog actions are bound. Finding P9-14-F001: ExAV's default name colours have a zero alpha byte, so only the shadow drew; the port draws them opaque. MAN-A15 and MAN-M06 closed. No simulation, protocol, save or content change.

**8 December 2026 — P9-13 content diagnostics, About and support:** ExAV's File → プラグイン一覧 (PluginListDialog) is [Game → Installed plugins](web-parity-workflow-diagnostics.md): the content sets the server selected (bundled `exav-stable-bundled 2` and any optional sets, with versions, catalog hashes and notices), then every plugin with ExAV's columns (the content set in place of the directory) plus its dependencies, sorted by a column click as in ListViewItemComparer. Help → FreeTrain Ex Avについて (AboutDialog) is About FreeTrain Online: build, protocol, save format and the world's and server's content identity with Copy details, and about.html's copyright lines; no video memory figure (P9-D006). A save the server rejects is explained from its head against the installed content before any replacement (MAN-A21/O10); nothing is imported. Findings P9-13-F001 (loadFailSafe drops the version) and F002 (four spellings of the ExAV project). MAN-D05, MAN-E14, MAN-O11, MAN-O15 and DEV-P27 closed. No simulation, protocol, save or content change.

**8 December 2026 — P9-12 remaining inspectors:** The last ExAV inspector and list actions are [bound or disposed](web-parity-workflow-inspectors.md). In Inspect, a click on a station or platform opens its properties (P6). A right click on a station opens its information (`Station.onRightClick` → StationInformationWindow); every other right click does nothing, as in ExAV. View → Station list keeps its P6-23 runtime. ExAV's 地価の検査 controller window is the **Land value inspection** panel: it shows the pointed ground and its current land value on hover, and on click or tap for touch screens (P9-12-A02/A03), because the port has no status line. Road → Accessories / Cars open the empty road-extension disclosure (P9-12-A06). The EN inspector's "Owner" label no longer splits (P9-12-X01). All 42 closure actions are bound; MAN-A13, MAN-A20, MAN-E03, MAN-W10 and DEV-A07 are closed; findings P9-12-F001/F002 concern the station list. No simulation, protocol, save or content change.

**8 December 2026 — P9-11 category tree:** By owner direction (OWNER-CATEGORY-TREE-2026-12-08), ExAV's CategoryTreeWnd (建物類別一覧) is the [Building catalog's Category tree](web-parity-workflow-categories.md). It replaces the flat Category list and the City group/subgroup lists. The tree runs from the menu groups to the 13 categories, then to City buildings' XML groups (with the half-voxel subgroup) and ground cover's LandController groups. Node identities are source strings; labels are localized. Selection follows focus, as in a TreeView. Show all (全表示) is on by default; turned off, it hides nodes without matching cards but keeps the selected path. Each node shows a card count and the current choice is marked. View → Building catalog opens the tree focused. The 252-category building taxonomy stays source-only for bundled content, because only the hidden null child is a GenericStructure. Findings P9-11-F001 (id-derived parents) and F002 (EraseBlankNodes drops the selection). DEV-P35 closed; DEV-A07 narrowed to P9-12. No simulation, protocol, save or content change.

**8 December 2026 — Settings touch-up (owner direction):** Settings → Error message display is now **Game message display**, with Show news ticker first and the status-bar choice reading **Show in the news ticker**. The timed status line, its 1–10 s display time and the 500 ms clearing tick are gone (OWNER-MESSAGE-TICKER-2026-12-08, [P9-08-A08](web-parity-workflow-messages.md)): such messages are the ticker's latest line, with a hidden live region for screen readers. The "Confirmed by server" and discarded-station-draft notes are gone. Settings no longer repeats Sound effects (Game → Settings → Sound effects stays). The [bankruptcy](web-parity-economy-bankruptcy.md) show-message switch and both help texts are removed, so every rescue reaches the ticker. The Owner's amount now applies on choice, without Apply/Cancel. Color-test train settings moved to the bottom.

**8 December 2026 — P9-03-A12/A13 and P9-05-A07, toolbar icons and buttons:** By owner direction, the [tool strip](web-parity-workflow-menus.md) draws vector traces of ExAV's `Toolbar.bmp` icons on their 16×15 grid, with pixel staircases as diagonals (`ToolIcon.svelte`). Inspect, Road and Land, which have no source icon, are drawn on the same grid; Special rails keeps the port line icon. The Trains button becomes ExAV's three train buttons (車両設置, 車両売買, ダイアグラム設定), each opening the Trains page of its Railway item and pressed while that page is open. The game time opens ExAV's `toolBar2` day/night buttons as a sub-panel that shares its choice with the [View panel](web-parity-workflow-appearance.md). No protocol, save or simulation change.

**8 December 2026 — P9-03-A11 tool strip:** By owner direction (option C), the [tool strip](web-parity-workflow-menus.md) follows ExAV's toolbar with 12 buttons instead of 19. One Special rails button replaces Bridge, Girder viaduct, Tunnel and Train garage, as they share ExAV's `SpecialPurposeRailController`. It opens the kind last chosen in the catalog and is pressed for all four. City buildings is also pressed for the soccer stadium. Signals, electric poles and speed limits have no button, like ExAV's menu-only plugins. Every task keeps its menu item, catalog cards and letter shortcut, which open that exact task. The P9-03 source toolbar equivalence (14 buttons, MAN-A01) is unchanged. No simulation, protocol, save or content change.

**8 December 2026 — P9-10 catalog completion:** The eleven remaining selector families choose from the [shared catalog](web-parity-workflow-catalog.md): nine new categories (platforms, passages, speed limits, electric poles, special rails, roads, ground cover, fences, special structures) in ExAV menu order, the half-voxel side beside its front direction on the City buildings card, and train purchase with retained browsing, length, search and filters plus plugin attribution. Each task names its choice and opens its own category; a card opens its task and page without changing the command. The generic selector's ランダム is a local Random design switch (P9-10-A09); no bundled definition has a second colour. Choices are local page state (P9-10-A10). Finding P9-10-F001. MAN-E05 and MAN-T10 closed; DEV-A07 narrowed to P9-11/P9-12. No simulation, protocol, save or content change.

**8 December 2026 — P9-09 sound effects:** `construction.wav` (5 / 200 ms), `train.wav` (1 / 300 ms) and `vehiclePurchase.wav` play at their [source triggers](web-parity-workflow-sound.md) through a `RepeatableSoundEffectImpl` port, one turn per applied publication (P9-09-A03): a construction cell's state rise, a train's move-count rise with the head inside, and this player's own accepted purchase, placement or removal (P9-D010, P9-09-A05). Construction and trains play only where visible on the local map (P9-09-A04). One local **Sound effects** switch, default on (`freetrain-online.sound.v1`), gates them and the departure bells and replaces the opt-in Enable sound button (OWNER-SOUND-SWITCH-2026-12-08, P9-09-A01); output starts at the first click or key press (P9-09-A02). The WAVs are the pinned ExAV bytes. Finding P9-09-F001 (bells keep the P6-20 one-element player). MAN-A15/D05/M06 narrowed to P9-13/P9-14. No simulation, protocol, save or content change.

**8 December 2026 — P9-08 messages and error presentation:** `showErrorMessageBox` and `messageDisplayTime` are one local [message preference](web-parity-workflow-messages.md) (P9-D005): a timed status line cleared on the first 500 ms tick strictly after 1–10 s, or persistent non-modal message boxes (P9-08-A01). Silent in both (P9-D017); the error icon and live announcements carry the cue. Unexpected browser errors are always persistent with a copyable ErrorMessageBox report (build, protocol, content set, world identity, causes, recent messages; P9-08-A03). Every command rejection and connection failure is one message (P9-08-A04). The owner-directed **news ticker** (OWNER-NEWS-TICKER-2026-12-08, P9-08-A05) floats left of the map controls with the latest message and expands to a scrollable history; a local Settings switch, default on. Findings P9-08-F001/F002. MAN-A15, MAN-M06, MAN-O11 and MAN-W12 narrowed to P9-09/13/14/HELP. No simulation, protocol, save or content change.

**7 December 2026 — P9-07 train tracking and map navigation:** ExAV's `TrainTrackingWindow` and the map's 列車追跡 item are the [View panel train section](web-parity-workflow-tracking.md): nested selection, live information, Move and Follow train, reached by View → Train tracking. Following re-frames the head car every frame and is released by a pan or minimap centring (P9-07-A02/A03). A dropped connection pauses it and the same world resumes it (P9-07-A05). View → Map and Ctrl+M focus the single map view (P9-D007). The embedded minimap (P9-D002, port addition) draws water, land by height, roads, rails, buildings and stations with the viewport frame. Click, tap, drag or arrow keys centre the map; it collapses from the map navigation; **Show minimap** is a local View switch, default on. Finding P9-07-F001 (unreachable null selection). MAN-M02 and MAN-O03 closed; MAN-A13, MAN-E03 and MAN-W10 narrowed to P9-12. No simulation, protocol, save or content change.

**7 December 2026 — P9-06 map view options:** ExAV's height-cut window and menu are the [View slider](web-parity-workflow-map-view.md) with the source なし/地表/±n labels; Shift+wheel and Alt/Option − / + / = step it (P9-D008) while the plain wheel keeps zoom. Drag scrolling follows `MapView.scrollByDrag` for every button and tool: more than 5 px, Ctrl and Shift ×2 sampled at the press, a release within 5 px still clicking, and the 16/8 px margin jump corrected (P9-F008). `hideTrees` and `drawBoundingBox` are local View switches (P9-D009); the drawing range is outlined in the retained buffer without ExAV's white fill (P9-06-F001). MAN-W11 and MAN-A14 closed; MAN-E03 and MAN-M02 narrowed. No simulation, protocol, save or content change.

**7 December 2026 — P9-05 appearance modes:** ExAV's 昼と夜/常に昼/常に夜 toolbar modes are a [Day and night choice](web-parity-workflow-appearance.md) in the View panel, beside a port Season choice (Follow calendar or Always spring–winter). They replace the Night and Winter switches. Follow clock is night before 06:00 and from 18:00 (Time.dayOrNight). Follow calendar uses Time.season, and like ExAV's PictureManager.reset repaint it shows a new season from 06:00 of its first day (P9-D016). Joining, reloading, a replaced world or a changed choice repaints at once. Choices are local per browser in localStorage, for all roles, and fall back to Follow on an invalid value (P9-D003); they are never world state. Catalog and formation previews redraw with the map (ExAV updatePreview). All 16 P9-02 appearance cases replay through production code. Adaptations P9-05-A01–A06. Closed: MAN-E01, DEV-A04; narrowed: MAN-O12, MAN-A20. No simulation, protocol, save or content change.

**7 December 2026 — P9-04 clock speeds and fast mode:** ExAV's [Time control](web-parity-workflow-clock.md) drives the shared clock. The command-bar toggle pauses and resumes. Its speed drop-down lists 一時停止, the two viewing presets, ゆっくり 0.5×, 普通 1×, 高速 2× and 最高速 8×, with exactly one item checked. A speed also resumes a paused clock, as ExAV's timer.Start() does, and the rate survives pause (P9-F006 corrected). Rates are Owner-only; Operators pause and resume at the confirmed rate. The Japanese status clock is Time.displayString. Fastest is the fixed 8× preset of P9-D004, measured with `TerrainTransportProbe --clock-rates`: it holds 99.5–99.7% of 8× on every committed and integrated world, with commands serviced every 50 ms pump. A 30 ms pump budget keeps the P7-32 medium capacity city responsive (P11). Finding P9-04-F001 (P11): the whole stock section is resent at each repricing. **Protocol 18** (rate 8); Save 14 unchanged. No simulation, booking or economic result changes. Closed: MAN-T01, MAN-O01.

**7 December 2026 — P9-03 menu, toolbar and shortcut equivalence:** ExAV's seven menus sit under [four menu launchers](web-parity-workflow-menus.md) in source order: Game (File, Settings, Help), View, Railway and Construction (Road, Construction), with one Menu list below 1,100 px (P9-03-A09). with one admissible plugin order recorded (P9-F011). Every tool strip task has a menu item that opens the same task and options, including the source dialog's mode. The tool strip, its letter shortcuts and the menu share one availability rule. Ctrl+Q runs Leave game (P9-03-A01) and Ctrl+M focuses the map (P9-D007). The bank/securities bitmaps are shown after their labels (P9-D018, owner review requested). The [delivery record](parity/workflow-delivery.json) binds all 87 residue and 9 adaptation actions; MAN-A01, MAN-M03/M04/M05, MAN-O02 and DEV-P08 are closed. No simulation, protocol, save or content change.

**6 December 2026 — P8 integrated acceptance:** [P8 acceptance](web-parity-p8-acceptance.md) closes bundled browser/portable economy scope against the three master gate parts (independent economic results, saved plugin state, registered contributions), with all 43 decisions disposed. The [P8 economy handoff](web-parity-p8-economy-handoff.md) gives P9 the economy action map and help facts, P10 the desktop economy import obligations and P11 the capacity findings. The P8-26 probe's small fill loop is corrected and a new test proves the 8,192-instrument bank limit. Next is P9.

**6 December 2026 — P8-27 economy content, localization, distribution and evidence reconciliation:** the [delivery audit](web-parity-economy-delivery.md) supplies current runtime, content, control, translation and distribution bindings for P8 (generated by `scripts/reconcile-economy-delivery.py`, in `check-web-prototype.sh`, 23 closure/corruption tests). No production, protocol, save or content change. P8 acceptance is linked above; P8-26's unrun measurements moved to P11.

**6 December 2026 — P8-25 economy save/reopen, checkpoint and recovery continuation:** the [continuation](web-parity-economy-continuation.md) re-runs the P8-23 integrated city beside a twin that is reopened from a disk checkpoint at every economy event minute (825 reopens), with branches cut one minute before, at and after the first occurrence of 13 event classes (stock updates, stock event dates, market listing and delisting, stadium completion, game day and both audience phases, decay, record timeout, month and the April fiscal year end) and of all 11 owner command kinds. At the five P8-23 milestones both the run and the twin equal the P8-23 saves byte for byte and the independent prediction. The loan warning, loan due and deposit due, which the P8-23 city cannot reach, run on the P8-24 economy world with explicit terms to Y2-04-10 and equal a new independent model (`scripts/economy-bank-timers.py`, `economy-bank-timers.json`). Three scenes (market listing, first game, April rollover) pass real server backup, graceful shutdown, torn temporary file, restart, independent restore and an exact replay of the oracle hour; eight corrupt, mismatched, forged or oversized inputs leave the world and named files unchanged. `economy-continuation.spec.ts` covers an EN Owner and JA Observer through a SIGKILL at the first game and the fiscal year end. No production, protocol, save or content change. Bundled browser/portable scope.

**6 December 2026 — P8-24 economy cross-tool, multiplayer and rollback regression:** the [regression](web-parity-economy-regression.md) extends the P7-30 harness to the economy on the P8-05 world (stadium, loan, deposit, stock market, listed subsidiaries) with short bank terms so that all eleven economy callback kinds run. A failure injected after each real callback (loan warning and due, deposit due, both stock updates, game play, both audience phases, record timeout, decay and new year) fails at exactly the first affected minute with byte-identical pre-minute state, repeats the same way, continues like the clean run when reopened without the fault, and halts the host with `minuteRejected`. A failing second callback discards the first one's bookings and draws; a game gate that would leave Int64 halts with `moneyLimit`. Through the network layer, Observers cannot write in any family, Operators cannot change the shared bankruptcy rule, eight concurrent commands across the bank, shares, subsidiaries and stadium apply once in FIFO order with unrelated quotes surviving, clock-only changes keep reviews while the 13:00 update and the close make them stale, lost receipts replay by identity even after the close, a cold host equals the live economy and world replacement fences every receipt and quote. `economy-multiplayer.spec.ts` covers an EN Owner, JA Operator and Observer on the committed bank world with no timing. No production, protocol, save or content change. Bundled browser/portable scope.

**6 December 2026 — P8-23 integrated economic scenario:** the [integrated scenario](web-parity-economy-integrated.md) extends the P7-29 city through commands with a stadium by the west station, bank deposits and a loan (repaid in part, then in full), stock trades, a subsidiary purchase and sale and stadium investment. It runs on the production minute across the April 1 fiscal year end to Y1-04-10. An independent model (`scripts/economy-integrated-scenario.py`) composes the P8-14 market, the P8-11 decided bank, the P8-18 season (with the source C# remainder before the world start), SubsidiaryCompany repricing and listing, P8-22's genre map and P8-21's balance-sheet quantities. It predicts every economy journal entry, listing, stock event date and game, plus five milestones' six-period reports, cash, bank, market, subsidiaries, stadium and balance sheet. Production matches it, milestone twins reopened a day earlier are byte-identical, and the EN/JA browser journey reads the same values across the rollover. Deposit maturity and loan due need a year and are left to P8-25. No production, protocol, save or content change. Bundled browser/portable scope.

**6 December 2026 — P8-22 registered-contribution closure:** the [closure](web-parity-economy-registrations.md) resolves all 483 bundled contributions, all 46 P0-03 consumer routes, the four engine registrations, the ConfigDialog options, the bank and stock `<settings>` and the code-read data files. Each one gets a runtime implementation or a named owner decision. The manual controller (OWNER-MANUAL-2026-11-07), BGM (OWNER-AUDIO-2026-10-27) and the debug window and A4/user-file music (OWNER-EXCLUSIONS-P0) are the only gameplay exceptions. The colour test was delivered by P5-25. Non-gameplay remainders go to P9, P9-HELP and P10. The owner directed that the game manual be a stand-alone, small-screen friendly website that a game dialog can also show in an iframe. `scripts/reconcile-registered-contributions.py --check --source-root` re-derives the 56 manifests, the settings and all 43 booking call sites from the pinned archive. `RegisteredBookingTests` drives every P4–P7 booking and the P5 resale through commands, and the sales report matches source-genre sums in every period. No protocol, save or content change.

**6 December 2026 — P8-21 computed balance sheet:** the [computed balance sheet](web-parity-economy-balance-sheet.md) replaces ExAV's sample-value page with an owner-approved, read-only sheet. Funds, bank deposits, stocks (assessed), owned subsidiaries (market price), owned land (sale value) and trains (resale value) make up the asset value. Bank loans are the liabilities, and net position is the difference. The owner compared ECON-D007 with ExAV's own logic and decided ECON-D041 (deposits and loans are the bank's running totals, as on the sales report) and ECON-D042 (trains at `Train.sell`'s reimbursement). An independent model (`scripts/economy-balance-sheet.py`) predicts the sheet of a mixed economy built through production commands, before and after the 13:00 stock update. Production and the EN/JA panel match it. The `/api/economy/balance-sheet` endpoint is additive within protocol 17 and sends Int128 totals; there is no save or content change. Bundled browser/portable scope.

**6 December 2026 — P8-20 stadium passenger integration:** [stadium passenger service](web-parity-economy-stadium-service.md) serves a real stadium from a real station and train. Station A's demand is the stadium's `Base` (10 at rest, audience/3 from +1 h to +3 h), uncapped through the special listener. Across two games the packed formation boards 594 of the crowd, books ¥11,404,800 at B, and A returns to 10 at +3 h. The crowd raises A's transport logs and, through them, its development plan strength. An independent model (`scripts/economy-stadium-service.py`, on the P8-18 season model) predicts every hour and train call, and the live session matches it at every minute with exact reopen. The EN/JA browser scenario reads the same figures in station information, train information and the sales report. No simulation, protocol, save or content change; the station supply help now explains the stadium. Bundled browser/portable scope.

**6 December 2026 — P8-19 stadium properties browser workflow:** [stadium properties](web-parity-economy-stadium-properties.md) ports ExAV's `StadiumPropertyDialog` as the Inspect panel of a completed stadium: stadium and team names (OK/Cancel), recent results with month/day, opponent, score and attendance, the unplayed fixtures (ECON-D034), the season record, strength and popularity, and Boost team PR/Reinforce the team through the reviewed `stadium` quote (10,000,000 each, charged even at 100). The new `renameStadium` command (additive within protocol 17; Save 14 unchanged) is free and drawless and fenced on the confirmed names, so a draft survives game phases and is stale only after a peer's rename. The 40 source strings and 18 opponent names are EN/JA (ECON-T010: English city parodies, nine consolidated from the historical English release), checked against the P8-01 review and the pinned archive. Bundled browser/portable scope; passenger service remains P8-20.

**6 December 2026 — P8-18 season schedule, games and attendance:** [stadium seasons](web-parity-economy-season.md) proves the P8-04 season consumers on a real stadium built and completed through the P8-17 tool path. Three seeded traces (seeds 1, 35 and 6, built October, December and February; 1,052 callback minutes, 317 games over more than two seasons each, one with monthly reinforce/PR) are re-derived by the independent `scripts/economy-stadium-traces.py` and replayed through the live mixed session. Every callback minute matches: state digest with pending stadium callbacks, SoccerTeam receipts, fixtures, listener `Base`/`Entering`, station demand and owner revision. Save/reopen at game-day, audience-phase, December-gap, new-year, shared-minute and investment points continues byte for byte. ECON-D034: the record keeps the source fixture list beside the corrected one for the seeded and the P8-02 December traces. No production, Save 14/protocol 17 or content change; domain/session scope.

**6 December 2026 — P8-17 stadium producer, construction and rendering:** [stadium construction](web-parity-economy-stadium-construction.md) adds the Soccer stadium tool (build/remove, shortcut K) over the shared `editFixedCity` command. Placement follows `PThreeDimStructure` legality with no spend; natural completion books ¥330,000,000 under サッカーチーム, opens the season (`StadiumSeason.Open`) and attaches the special `city-stadium` listener (reach 20, uncapped), whose population follows the game phases. Removal books the source 30,000,000 Subsidiaries charge (finding ECON-F006, P8-02 fixture corrected) and cancels every stadium callback. The catalog compiles `stadium.bmp`/`stadium_n.bmp` as a fixed-3d recipe (new hash `0d444d7e…`, 122 pins re-pinned after reproducing the old values); Save 14/protocol 17 extended additively. Seasons, properties and passenger service remain P8-18–20.

**5 December 2026 — P8-16 stock market and holdings browser workflows:** [stock panels](web-parity-economy-stock-panels.md) add the Stock market panel (companies grouped by business type, daily/monthly chart, buy/sell with commission and total before Confirm, the editor MAX, stale reviews after peer trades or updates, status and next opening) and the Stock holdings panel (book cost, market value, gain). Owner decisions: ECON-D038 admits trades only while the market is open; ECON-D039 saves the newest 16 economic events as market news, listed in the panel and notified on every peer when they name a held company or the economy. **Save 14/protocol 17.** Owner decision ECON-D040 settles finding ECON-F005: the price log opens at the opening price instead of ExAV's zero candles.

**5 December 2026 — P8-15 stock trading domain:** [stock trading](web-parity-economy-stock-trading.md) ports `StockData.buy`/`sell`, `calcCommition`, `calcBuyableStocks` and the holdings getters as `StockTrading`. Trades are in units of 100 shares at the current unit price, with the 1% truncated commission, price impact `price*amount/total`, average book cost (kept by a sale) and one Others booking. The new `tradeStock` command runs under the existing `company` quote. FIFO execution revalidates the price, the float or holding and the cash MAX, and refuses rather than re-clamps; there is no trading-hour gate (ECON-D018). ECON-D019 computes the arithmetic in checked Int64 and refuses a stored price out of range. All P8-02 trade cases, all 71 bundled MAX purchases and SCN-029 (cash 938,996, six units, price 10,060) reproduce in production. Finding ECON-F004: the port bounds a purchase by the MAX, where ExAV let typed amounts exceed it. Additive within **protocol 16**; Save 13 unchanged. Panels are P8-16.

**5 December 2026 — P8-14 economy simulation, trends and economic events:** the [stock simulation](web-parity-economy-stock-simulation.md) ports `Economy`, `Trend`, `BusinessType`, `Company`, `StockData`, `EventManager` and `EconomicalEvent`: creation (ECON-D020 draw order), the 01:00 major and 04:00 minor six-hourly updates, new-day candles, month-start company accounting (ECON-D024), and events with single, random, arrayed, branched and for-each effects and tables, on `stock-economy`/`stock-effects`/`stock-tables` in source order. A mixed world opens its market on its first live minute (ECON-D037, plan adaptation), seeded from the elapsed day. Seeded traces for seeds 0 and 7 from Y1-04-01 08:00 to Y2-05-01 08:00 (6,320 updates, 799 events) match an independent model (`economy-stock-traces.py`) update by update; save/reopen continues exactly, and a failed minute rolls back whole. A P8-03 observation is corrected: ExAV re-accounts at load rather than collapsing prices. Save 13 and protocol 16 unchanged; P5–P7 queue/revision expectations and save pins re-pinned with an activation-disabled proof.

**5 December 2026 — P8-13 stock market content and preparation:** the [stock market content](web-parity-economy-stock-content.md) prepares ExAV's `typelist.xml`, `companies.xml` and `events.xml` into the bundled catalog's `stockMarket` section: 39 business types, 71 companies and 9 events in manifest load order, the `businessHour`/`eventSpans` settings, and per-file hashes. Preparation follows the source parsers and rejects any structure that the source would reject, crash on or silently drop; `sample.xml` stays inert. The server exposes typed records (`PreparedContentCatalog.StockMarket`), and the browser has a generated name catalog with EN/JA classification of all 129 names and messages. Company names are romanized in English (ECON-T007). Event messages remain unpresented Debug text until the owner approves a news design (ECON-T008). The data reproduces every data-bound P8-02 fixture. The catalog hash changes; Save 13 and protocol 16 do not.

**5 December 2026 — P8-12 bank counter and bankbook browser workflows:** the [bank counter and bankbook](web-parity-economy-bank-counter.md) port ExAV's `BankCounterForm` and `BankbookWindow` as the Game ▸ Bank counter and Game ▸ Loans and deposits panels. The counter keeps the source tabs (借入/返済/定期預金/定期解約), term radios with rate labels, MAX and 95/75/50/25% fills, and multi-select repay and cancel lists. Each transaction reviews the P8-11 `bank` quote, clamps with the source messages and sends only on Confirm. A change to the debt limit or a reviewed instrument, the 17:00 close or an expired quote withdraws the review. The source's automatic opening becomes the status and the time to the next opening. The bankbook lists the source loan and deposit columns plus current and maturity amounts. Values mirror P8-11 in binary64 from the published bank. The ECON-D016 30-day loan warning is one non-blocking, dismissible notice per loan on every peer, derived from the published transition. No protocol or save change (protocol 16, Save 13).

**5 December 2026 — P8-11 bank domain:** the [bank domain](web-parity-economy-bank.md) ports ExAV's `BankModule` counter rules. Every mixed world has the bank. `borrowBank`, `depositBank`, `repayBank` and `cancelDeposit` run under a `bank` quote (status, next opening, debt limit, rates, instrument values) with the source rate functions, Others-genre bookings, the ECON-D012 limit and an ECON-D014 status-OPEN gate at FIFO execution. The owner settled ECON-Q001/Q002 as ECON-D035 (a closing repayment takes the recalculated totals) and ECON-D036 (closing removes the due callback, so nothing is charged, renewed or paid twice). All P8-02 bank terms, hours and settings, and the 11 decided traces (a separate checked record), reproduce in production. Additive within **protocol 16**; Save 13 unchanged. Counter and bankbook panels are P8-12.

**4 December 2026 — P8-10 subsidiary market browser workflow:** [subsidiary trading](web-parity-economy-market.md) ports ExAV's `MarketWindow` as the Game ▸ Subsidiary trading panel. The 自社/他社 toggle shows owned companies or the companies on sale (newest first) with the source 名前/評価額/収支/売上/経費 columns and each owner's location. The lists come from a read-only `POST /api/economy/subsidiary-market` query that is fenced like the sales report and refreshes live on listing, trade and repricing. 移動 (Go to) frames the owner locally. 購入/売却 reviews the company's quote, and only Confirm sends `tradeSubsidiary`. A peer trade or repricing of the reviewed company makes the review stale, in the browser and at the server. The city inspector adds the subsidiary status (ECON-D008, including half owners) and valuation. Additive within **protocol 16**; Save 13 unchanged.

**4 December 2026 — P8-09 subsidiary market domain:** the [subsidiary market](web-parity-economy-subsidiaries.md) ports ExAV's `SubsidiaryCompany`/`SubsidiaryMarket` rules. Repricing lists an unowned company on a one-in-ten `subsidiaries` draw and delists a listed one (ECON-D009). The authoritative `tradeSubsidiary` command buys a listed company or sells an owned one at its current price under the Subsidiaries genre, revalidating price, listing and ownership at FIFO; ownership is P7 `Owned` for fixed/variable owners and `OwnedHalves` for half owners (ECON-D008). ECON-D010 assigns the current valuation instead of the source's cumulative `price +=`. A city world without economy state is the empty market and gains the state with its first listing or trade, so the P7 seed-3 trace is rebased: its half building is listed at minute 23,803. All 6 P8-02 market traces and 14 parameter cases reproduce in production. Additive within **protocol 16**; Save 13 unchanged.

**4 December 2026 — P8-08 shared bankruptcy settings and notification:** the [bankruptcy settings](web-parity-economy-bankruptcy.md) port ExAV's ConfigDialog 破産 tab. The rescue increment (10^10/10^11/10^12) is an Owner-only world rule. `configureBankruptcy` admits exactly the three offers, reschedules nothing and affects later bookings only. The show-message flag is a per-browser preference. The source's modal per loop iteration becomes one non-blocking notice per rescued booking (ECON-D006), presented from the newest 16 rescue receipts in the live projection. Restore now derives each retained rescue's increment from its own entry (offered or current, minimal count), so earlier rescues reopen exactly after a change without a save change. **Protocol 16**; Save 13 unchanged.

**4 December 2026 — P8-07 daily and monthly history views:** the [daily and monthly histories](web-parity-economy-history.md) port ExAV's 月間売上履歴/年間売上履歴 windows as views of the sales report, opened by its 過去30日/過去12ヶ月 launchers: Sales/Expenses/Balance modes, one row per closed day or month and one column per displayed genre, and a per-browser genre list for each history (ECON-D004). A read-only `POST /api/economy/account-history` returns the visible 31/12 windows of `HistoryAt(now)`; the hidden 32nd/13th slots stay server-side. This is additive within protocol 15, and Save 13 is unchanged. Exact P8-02 windows are checked through the session, after `Compact()` against the uncompacted ledger, and in Chromium across April 1 with a JA Observer, reconnect and checkpoint restart. The graph, font and dead Close items are dispositioned. Next is P8-08.

**4 December 2026 — P8-06 account summary report:** the [account summary report](web-parity-economy-report.md) is the first playable economy panel: ExAV's sales report with its six periods, per-genre sales/expenditure/balance, funds and bank borrowings (ECON-D005), and the genre selector as a per-browser preference (ECON-D004). A read-only `POST /api/economy/accounts` observes `HistoryAt(now)`; the panel refreshes on any booking, at midnight and when the bank total moves. This is additive within protocol 15, and Save 13 is unchanged. Exact P8-02 recorder/report values are checked through the session and in Chromium across midnight and the April month end, with a JA Observer peer, a live peer booking and checkpoint restart. Also fixed: `investStadium` was missing from the socket command shape check (P8-05), and the browser transport helper still sent protocol 13. Next is P8-07.

**4 December 2026 — P8-05 economy persistence, transport and authority:** the [economy transport contract](web-parity-economy-transport.md) adds Economy format 1 through a reviewed **Save13/protocol15** change (Save12 rejected and kept as historical fixtures). The live session and codecs accept economy state with exact queue membership; snapshots and deltas publish it with explicit wire bounds and no truncation. A due economy callback without a consumer halts with `economyConsumerUnavailable`. Read-only quotes cover every family; `investStadium` is the first authoritative economy command (Observers refused, quote revalidated at FIFO, SoccerTeam receipt). The shared bankruptcy increment stays with P8-08. No browser economy workflow yet; next is P8-06.

**4 December 2026 — P8-04 economy scheduler:** the [scheduler contract](web-parity-economy-scheduler.md) registers every state-changing economy callback with its source timing. Stadium seasons, bank maturities and warnings, and subsidiary market selection run in one detached minute, with FIFO equal-time order, whole-minute rollback, source-ordered draws (`RandomEx.Next2D`) and named receipts in source genres. Owner removal tears the economy down in the same successor. P8-02's stadium, bank, stock-schedule, market and ledger traces reproduce detached. The live session and codecs still refuse economy state (P8-05). Stock updates wait for P8-13/14, and ECON-Q001/Q002 must be settled before P8-11. Save12/protocol14 are unchanged.

**3 December 2026 — P8-03 economy state:** [canonical economy state](web-parity-economy-state.md) adds the stadium's サッカーチーム account genre through a reviewed **Save12/protocol14** change. Save11 is rejected without conversion and kept as historical rejection fixtures. The ledger gains ordered spend/earn calls and refuses genre-history overflow at booking. Strictly validated detached state now covers the subsidiary market, bank, stock market and stadiums. No live economy workflow or codec exists yet; next is P8-04. The stadium fixture-list defect (ECON-Q003) is corrected as ECON-D034: the played game is removed instead of the first fixture.

**2 December 2026 — P8-01 source review:** [economy/plugin contract](web-parity-economy-contract.md) pins all 13 P8 declarations and 325 controls with 32 decisions. Owner policy ECON-POLICY-001: port ExAV closely; eight obvious defects or scale mismatches (loan limit ×1000, cumulative subsidiary price, bank totals, dead loan warning, Int32 stock trades, counter closing hour, zero-debt display, zero-score division) are corrected with required code comments. No P8 runtime; next is P8-02 independent fixtures. Save11/protocol13 unchanged.

**11 November 2026 — P7-04 detached generic construction:** [construction lifecycle and evidence](web-parity-city-construction.md) shares source gates/progression with railway accessories, binds caller-specific bookings/ownership and saved streams, and validates completion/cancellation/rollback through the existing clock. Live city codecs/authority follow P7-05; actual land-value and station-provider attachment follow P7-06/07. Save10/protocol9 unchanged.

**11 November 2026 — P7-03 detached city state:** [canonical city contract](web-parity-city-state.md) binds all 209 reviewed declarations and composes city ownership, producers, construction, heat/search state and valuation inputs into the existing mixed world. Complete detached round-trips and strict invariants are verified; live lifecycle/save/transport follow P7-04/05. Save10/protocol9 unchanged.

**11 November 2026 — P7-01 source review:** [city/development contract](web-parity-city-contract.md) pins all 209 assigned declarations and 215 controls with 20 explicit decisions, exact source/translation/dependency ownership and current-value land resale. No P7 runtime or source-correction acceptance; next is P7-02 independent fixtures. Save10/protocol9 unchanged.

# Web parity coverage inventory

**Owner audio decision — 27 October 2026:** [BGM is deferred to a future improvement project](web-audio-policy.md). TinySynth demonstrated feasibility but produced audible pops/crackles and has been removed with its player and music controls. Sound effects and six bell previews remain. Digital audio, including reimagined MIDI compositions, is allowed; BGM/MIDI playback is no longer a P2/P9 or parity exit requirement.

**P3-01 source contract complete — 27 October 2026:** [terrain contracts and decisions](web-parity-terrain-contract.md)
bind 40 pinned files, 12 terrain decisions, a separate generation compass policy,
77 literal fixtures and 59 source-bound text records. The owner retains the simple
global water plane. Source/fixture checks close P3-01 only; runtime, browser and
P3 acceptance remain open. Next is P3-02 requests/profiles/budgets.

**P3 planning — 27 October 2026:** [world creation, generation and terrain](web-parity-world-generation.md)
records ExAV's actual empty-world/heightmap/forest/creek facilities and the
owner-requested configurable procedural generator, with 17 implementation slices
and [18 pinned source bindings](parity/world-generation-review.json). Source parity
and added generation heuristics have separate acceptance scope. Implementation
and P3 acceptance remain open; existing P2 deferrals are preserved.

**P2-01 update — 25 October 2026:** [canonical bundled preparation](web-parity-bundled-preparation.md)
replaces historical normal-build inputs with pinned stable ExAV resources,
UTF-8 manifests, converted sheets and a prepared metadata registry. Full P2
recipe/rendering/optional gates remain open. The live reference remains
`reference-spatial-4`, content v2 and Save 5; earlier slice identities below are historical.

**P1-02 update — 22 October 2026:** [canonical clock/calendar/scheduler](web-parity-clock.md) now runs in the live reference world with Run/Pause/Step, ruleset `reference-spatial-2` and Save 3. Canonical Save 2 upgrades explicitly at source start time, paused. The P1-01c static-world/Save 2 descriptions below record that earlier slice.

**Owner policy update — 22 October 2026:** [prototype Save 1 support is retired](web-parity-runtime-policy.md). Unsupported inputs report an error and preserve the current world/files; automatic and manual prototype writes are disabled. Earlier Save 1 compatibility/continuation statements below are historical and superseded. Canonical spatial Save 2 now ships with [P1-01c](web-parity-reference-world.md); full-world persistence remains open.

**P1 follow-up:** [spatial client/server integration](web-parity-spatial-integration.md) now delivers protocol 3, per-car heading reads and server-checked target alignment. P1-01c now replaces the default prototype runtime with a canonical H/V reference loop and spatial Save 2. Clock/economy/train gameplay remains pending.

**Final phase review — 21 October 2026:** [P0 coverage/specification is closed and P1-01 spatial primitives are implemented/tested](web-parity-phase-gates.md). P1–P11 and UX/native acceptance remain open. Earlier dated open-P0 statements below describe the pre-review state; source statuses/pins and runtime limitations retain their meaning.

**Authority replaced — 20 October 2026:** the current parity source is **FreeTrain ExAV 2.1.1.12**, repository `/Users/dmark/dev/freetrain-exav-archive` at **`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`** (SVN r115), **subtree `trunk/`**, including its bundled `plugins/`. This repository's old `core/`, `plugins/`, archived desktop source and original-FreeTrain `1f755ca` are historical comparison and English-translation donors only. They do not define current game behavior, bundled coverage or a second parity target.

**P0-01 discovery, P0-02 source reconciliation, revised P0-03 workflow/scope reconciliation and P0-04/P0-05 source specifications completed — 20 October 2026; P0-06 scenario specification and [P0-07 coverage/estimates report](web-parity-report.md) completed — 21 October 2026; P0-08 optional specification and [P0-09 source integration](web-parity-exav-integration.md) completed — 21 October 2026; the overall P0 gate remains open.** The separate [stable ExAV inventory](web-parity-exav-inventory.md), [source selection](parity/exav-baseline.json) and [ledger](parity/exav-ledger.json) now pin and inventory archive `trunk/`: 1,041 files, 56 manifests / 482 direct declarations, 456 C# files, 298 lexical UI bindings and 195 serialization candidates. The [ExAV content review](web-parity-content.md) now reconciles all bundled declarations/resources, source/project bindings, recipes/state and XML translation candidates. [P0-03 reconciliation](web-parity-actions.md) assigns 87 workflow families, all 483 declaration/generated-child consumers and 56 bundled dependency closures, with 15 reviewed differences. Per-control/dependency detail, granular reciprocal MAN/DEV links and translation classification are mandatory in each implementation slice; see [incremental feature completion](web-parity-actions.md#incremental-feature-completion). Neither discovery nor source reconciliation establishes implementation/runtime parity.

**P0-04 source specification complete — 20 October 2026:** the
[geometry/clock/train specification](web-parity-geometry.md),
[four-chain dependency review](web-parity-geometry-dependencies.md) and
[expanded gallery review](web-parity-geometry-gallery.md) reconcile stable ExAV
with 98 distinct reviewed files. Separate generated tables retain 60 patterns,
16 supports, level/slope poses and attachments; source deltas cover costs,
forwarding, speed limits, platforms and drawing. The 152 rail/car studies remain
separate from 332 expanded crop records and 1,176 expanded compositions. Six raw
and 12 composition records explicitly diagnose the source-invalid stair crop;
no correction or native pixel outcome is inferred. All 28 contact sheets were
inspected; 88 Python tests and ExAV/historical reproducibility checks pass.
**P0-04 is closed at source-specification level.** Overall P0 and
implementation/runtime/native/save-continuation gates remain open.

The existing `parity/historical/baseline.json`, `base-ledger.json`, action/content reviews, geometry/scenarios and serialization/transition reports below still pin the original-FreeTrain source and earlier implementation revisions. They retain their historical provenance and have **not** been repinned. Passing their historical `--check` commands verifies historical reproducibility, not ExAV coverage. Reuse reviewed results only after checking ExAV symbols and their dependencies. See the maintained [P0-09 authority/scope reconciliation](web-parity-exav-integration.md) and [coverage report](web-parity-report.md).

**P0-05 source specification complete — 20 October 2026:** the
[contract/persistence review](web-parity-persistence.md) reconciles all 195 stable
serialization candidates (377 declarations, 1,048 fields), 26 semantic dependencies
and 24 implementation files. Separate ExAV transition/serializer outputs replace
historical profile names. Both supplied older saves were inspected inertly;
the owner-reported 0.6.2 save has two field-name layout differences from stable,
the 0.4 save has 12. No stable runtime save, migration or continuation is claimed.
Overall P0 remains open; P0-09 source integration is recorded [separately](web-parity-exav-integration.md).

**P0-06 source-scenario specification complete — 21 October 2026:** the
[scenario reassessment](web-parity-scenarios.md) and [maintained cases](parity/exav-scenarios.json)
specify 31 independent source cases, 38 hashed files, six bilingual workflows,
three proposed city profiles, two integration companions and a full-content gallery.
Packed boarding/fare/cost, catchment/calendar/growth, timers, resale, bank/stocks
and fiscal reports have explicit expectations; four source anomalies retain phase
owners. Source/hash/arithmetic/recipe checks do not establish generated-city
legality, runtime parity, measured capacity or native acceptance. Overall P0 remains open; P0-09 source integration is recorded [separately](web-parity-exav-integration.md).

**P0-07 reporting complete — 21 October 2026:** the [coverage/difference/translation report](web-parity-report.md) separates source specification from implementation evidence, justified reuse from rederivation, current bundled totals from historical optional-copy counts, and pending translation work. It provides provisional phase ranges (210–390 bundled engineering days remaining, separate conditional optional allowance), source-defect owners and unchanged UX/native gates. Canonical optional totals are now supplied by the separate P0-08 review below. Overall P0 remains open.

The original Windows manual, online manual and developer wiki remain historical workflow/authoring evidence. Reconcile their claims and `MAN-*` requirements with stable ExAV source and owner decisions before treating them as current behavior. The delivered browser UX/multiplayer contracts remain implementation requirements, independently of historical game-source authority. `freetrain-modern/main` remains a useful modern Avalonia reference for its full toolbar, building catalog, rail laying and other implemented UI actions.

ExAV is Japanese-only. Carry existing English translations over during each feature slice, keyed to ExAV symbols/resource keys or contribution IDs with Japanese source text/hash and English donor/review status. Keep rules/numeric data and stable identities from ExAV. Existing bilingual shell text remains reusable; changed/new catalog, controls, errors, reports and help need explicit English/Japanese coverage. Translation donors are not gameplay or plugin-definition authorities.

**P0-08 source inventory/specification complete — 21 October 2026:** the
[canonical optional V2 review](web-parity-optional-plugins.md) pins
`freetrain-online-plugins-nonfree` at `c8ec62e47a7f5089b666e57072164a0e14934466`
and separately verifies normalization at `55ac13e7d292b1d003cf6f97a63be1675d7202f4`.
All 452 manifests / 11,484 declarations / 23,417 generated children / 4,399 media
are inventoried; the stable immediate-child profile selects 450 manifests and
11,470 declarations, retaining two nested source-only copies. Keep LGPL bundled
and non-LGPL optional inputs, outputs, identities, notices and packages separate.
The owner-directed launch contract accepts explicit plugin-set directories and
adds a localized credits button per enabled set from its own XML metadata.
Conversion/loading, resource repairs, credits UI and runtime/save acceptance remain
P2/P9/P10/P11 work. Default builds have no optional sibling dependency; overall P0 remains open.

**P0-09 source integration complete — 21 October 2026:** the [maintained reconciliation](web-parity-exav-integration.md) maps all EXAV-01–16 requirements, preserves EXAV-D01–06 and two build/input gaps, assigns all 465 stable code files and separates six archive profiles. Registered delegation remains included with defects; the bus stub, unproven stop timer and beta/alpha demand/time models do not establish stable capabilities. Source assignment does not promote discovery status or close feature detail, build-input migration, overall P0 or the UX/native handoff.

The current ExAV discovery outputs are:

| File | Meaning |
| --- | --- |
| [Authority/scope reconciliation](web-parity-exav-integration.md), [rules](parity/exav-integration-rules.json), [review](parity/exav-integration-review.json) | P0-09 source integration: EXAV-01–16, eight gap dispositions, 465 stable code assignments, six branch identities and explicit implementation handoffs |
| [Optional V2 review and loading contract](web-parity-optional-plugins.md), [rules](parity/exav-optional-rules.json), [metadata](parity/exav-optional-review.json) | P0-08 source inventory/specification complete; separate canonical pins, selected profile, dependencies, diagnostics, translations/notices and owner-directed directory/credits contract; runtime pending |
| [ExAV coverage and estimates](web-parity-report.md) | P0-07 reporting complete; evidence levels, differences/reuse, translation gaps, optional-set accounting, phase sizing and UX/native handoff limits |
| [exav-baseline.json](parity/exav-baseline.json) | Archive commit/subtree, stable engine/V2 identity, root/scope dispositions and generated-registration source review |
| [ExAV scenario specification](web-parity-scenarios.md), [cases/profiles](parity/exav-scenarios.json) | P0-06 source specification complete; fixture implementation, legality and runtime/performance acceptance remain open |
| [exav-ledger.json](parity/exav-ledger.json) | Separate namespaced source/content/UI/save discovery, hashes, project memberships/dependencies, translation references and open review fields |
| [Bundled content reconciliation](web-parity-content.md), [ExAV review](parity/exav-content-review.json), [ExAV rules](parity/exav-content-rules.json) | Current P0-02 source accounting, recipes/effects/state, XML text inventory and explicit handoffs; historical review retained below |
| [ExAV discovery report](web-parity-exav-inventory.md) | Fresh accounting, source differences, build gaps, limits and explicit-source reproduction commands |
| [Player action reassessment](web-parity-actions.md), [rules](parity/exav-action-rules.json), [review](parity/exav-action-review.json) | Current P0-03 scope closure: 87 workflow families / 46 consumer groups, all 298 bindings / 1,108 surfaces / 483 contribution decisions; text/control details are slice obligations |
| [Manifest encoding conversion](parity/exav-manifest-encoding-review.json) | EXAV-ENC-001: separate working-tree evidence for 56 Shift-JIS → UTF-8 manifests and the UTF-8 fallback metadata reader; pinned archive provenance remains unchanged |

Superseded original-FreeTrain artifacts and supplemental historical evidence now
live under [parity/historical/](parity/historical/README.md). Their source pins,
IDs and review status retain their original meaning. The
[artifact index](parity/README.md) distinguishes them from current ExAV outputs.
The reference artifacts below retain historical provenance except where explicitly marked ExAV:

| File | Meaning |
| --- | --- |
| [baseline.json](parity/historical/baseline.json) | Historical original-FreeTrain revisions/counts/root dispositions; its old “canonical” labels do not select the current ExAV authority |
| [base-ledger.json](parity/historical/base-ledger.json) | All 54 manifests, declarations/generated children, resources, source files, UI bindings and serialization candidates |
| [base-content-review.json](parity/historical/base-content-review.json) | P0-02 source reconciliation: complete recipes, build mappings, aliases, resource graph, notices and contribution/instance state evidence |
| [content-rules.json](parity/historical/content-rules.json) | Maintained decoding/crop/anchor/effect/state rules and explicit difference dispositions |
| [extra-suite-ledger.json](parity/historical/extra-suite-ledger.json) | Separate metadata inventory for the 228-manifest non-free suite; no artwork or binaries |
| [action-map.json](parity/historical/action-map.json), [action-review.json](parity/historical/action-review.json) | Complete P0-03 source mappings and generated control/contribution/manual evidence; missing gameplay stays explicit |
| [Player action reconciliation](web-parity-actions.md) | Workflow destinations, dynamic registration routes, configuration/gesture review and source-only dispositions |
| [Manual workflow oracle](web-parity-manual.md) | Chapters 2–4: toolbar/menu/task-window requirements, source differences and pending acceptance cases |
| [Online manual comparison](web-parity-online-manual.md), [snapshot inventory](parity/historical/online-manual-review.json) | All 16 saved pages, individual edit/capture dates and hashes; added details, source gaps and MAN-O01–16 / MAN-A17–22 follow-through |
| [geometry.json](parity/historical/geometry.json) | Source-derived eight directions, 60 rail patterns, 16 support slices and traffic draw order |
| [Geometry/clock/train specification](web-parity-geometry.md), [ExAV geometry](parity/exav-geometry.json), [behavior tables](parity/exav-geometry-behavior.json) | P0-04 source specification complete: initial 56-file/11-delta review, four dependency chains and expanded gallery; 98 distinct reviewed files, 152 rail/car studies plus separately counted expanded records and explicit source diagnostics |
| [scenarios.json](parity/historical/scenarios.json) | Initial independently calculated acceptance examples; implementation status stays explicit |
| [Domain transition design](web-parity-domain-transition.md) | Draft spatial/time/save/pack boundaries and migration policy |
| [Contract/content/persistence specification](web-parity-persistence.md), [ExAV transition decisions](parity/exav-domain-transition.json), [source evidence](parity/exav-persistence-rules.json) | P0-05: eight-direction/version boundaries, explicit prototype compatibility mode/reference disposition, pack requirements and authority/draft/readiness obligations; implementation remains P1/P2/P10 |
| [ExAV serializer type/field inventory](parity/exav-serialization-review.json) | P0-05: all 195 candidate files, 377 declarations, 1,048 fields, nested identities/inheritance, custom serializers/callbacks and explicit exclusions; not a compiler, importer or runtime compatibility verdict |

The following details and reproduction commands describe the historical review
family. Use the [separate ExAV commands](web-parity-exav-inventory.md#reproduction-and-checks)
for current-source discovery. Run historical commands from the repository root
with Python 3.9 or newer; they do not validate ExAV behavior:

```sh
# Base generation/checks never discover or read a sibling checkout.
python3 scripts/inventory-parity.py
python3 scripts/inventory-parity.py --check
python3 scripts/reconcile-parity-content.py --check
python3 scripts/parity-rail-gallery.py --check
python3 scripts/review-parity-persistence.py --check
python3 -m unittest discover -s scripts/tests -v

# Explicit optional metadata inventory; source directory is configurable.
python3 scripts/inventory-parity.py --extra-root /path/to/freetrain_plugins
python3 scripts/inventory-parity.py --extra-root /path/to/freetrain_plugins --check

# Temporary review outputs, never release assets.
python3 scripts/inventory-parity.py --report tmp/parity-p0/inventory.md
python3 scripts/inventory-parity.py --action-report tmp/parity-p0/action-reconciliation.md
python3 scripts/reconcile-parity-content.py --report tmp/parity-p0/content-reconciliation.md
python3 scripts/parity-rail-gallery.py --gallery tmp/parity-p0/rail-gallery
```

The generator reads pinned Git objects, including archived original plugin
paths. It does not load .NET assemblies or reinterpret the current runtime catalog.
The extra suite's Fuji TV manifest has been renamed to `plugin.xml`; imports do
not need compatibility handling for its former uppercase extension. The pinned
historical inventory retains `plugin.XML` as the original source path at its
recorded revision. A full generation must reproduce byte-for-byte
under `--check`. Generated ledgers store one record per line for manageable diffs;
all text remains literal UTF-8.

Each pack supplies its baseline revision for every contained record. Coverage IDs
identify the original path, manifest declaration ordinal/ID, generated child ID or
UI binding. Records carry dependencies, reachability, scope, behavior, modern
destinations, fixtures, evidence, status and differences. Source/resource records
also carry SHA-256 hashes. Empty destinations/fixtures/evidence mean **unassigned**,
never implemented or verified. `inventoried` is the only implementation status
assigned by discovery. Future reviewed status changes belong in maintained review
inputs, rather than manual edits to generated output. The action map is the first
such input; its mapping status is separate from implementation status.

Declarations of type `contribution` register factories, not catalog items.
`GenericStructureContribution.loadSprites` registers a primitive for each
color × sprite-direction pair using `{parent}-{color}:{direction}`. Children
have their own records. Its eight-entry direction fallback table is preserved;
height variations are recipes rather than additional registered IDs. Enumeration
does not prove that every recipe constructs successfully. P0-02's separate content
review now specifies half-voxel combinations, train composition/reversal/recolors,
implicit resources and crop/anchor/effect rules, retaining complete ordered
declaration trees and source hashes. Conversion and runtime fidelity remain open;
neither scanner is a complete importer.

Source and UI scanning is lexical. It finds class/interface/enum names, serialization
markers, selected event subscriptions and `Command` registrations. It is not a C#
semantic parser, complete nested-type graph or proof of reachability. P0-03's
[separate source reconciliation](web-parity-actions.md) now reviews all 248 bindings,
985 additional surfaces across 180 source reviews, and dynamic declaration/generated
routes. Explicit reviewed reachability, missing destinations, adaptations and
source-only/excluded dispositions remain distinct from implementation status.
All 45 manual requirement families have reciprocal source/workflow links. No
implemented Undo/Redo binding was found in the reviewed baseline core/lib C# source;
do not add it to scope without a reachable implementation.

P0-05's separate serializer inventory now expands every candidate file into
nested declarations/fields and resolved source inheritance, retaining custom
writer keys/type substitutions, excluded fields, callbacks and unresolved
framework bases. Its explicit [mapping rules](web-parity-persistence.md) and
opt-in local ExAV record review supersede the initial file-only state scan.
They do not establish compiler reachability, exact CLR wire layouts, safe service
import or historical continuation. The owner sample remains outside base CI and
runtime assets; default generation does not search local saves or optional packs.

Resource edges distinguish exact/case-folded matches, missing resources and external
references. Missing DLL paths frequently describe historical build outputs whose
source remains present; these are review diagnostics, not evidence of missing art.
Do not suppress the diagnostics or count them as resolved solely because a source
file has a similar name. The content review maps all 76 base DLL edges by exact
qualified type and project compile membership, keeping discovery diagnostics
intact. Per-resource manifest credits, notice hashes and unused/alternative file
dispositions are retained there. No individual image authorship is inferred from
a plugin credit. The extra suite's resource/permission review remains separate.

The extra suite is optional, separately inventoried and non-free under its authors'
permissions. Its collection README is permission/attribution evidence, not an LGPL
grant or proof of permission for every future browser derivative. The optional
ledger contains IDs/hashes/dependency/recipe metadata only, is not a prepared pack,
and is outside the runtime content/build inputs. No originals, DLLs, converted
images or visual captures from that suite are copied into the base distribution.
Default inventory generation works without that repository. Real asset conversion,
separate pack artifacts and startup loading are later deliverables.

Preserve the existing [UX contract](web-game-ux.md),
[multiplayer authority/lifecycle rules](web-multiplayer-operation.md), and protocol,
content and Save v1 compatibility until a reviewed replacement exists. P0 inventory
and specifications can proceed while physical-device acceptance remains unverified;
gameplay implementation follows the existing UX handoff gate.

Browser test runs create a fresh evidence directory under the checkout's temporary
directory. `FREETRAIN_ONLINE_BROWSER_EVIDENCE` selects an explicit run directory, with
`responsive-layout`, `ui-preferences` and `map` measurement subdirectories,
plus the network measurement. The former `FREETRAIN_ONLINE_UX1_EVIDENCE`,
`FREETRAIN_ONLINE_UX2_EVIDENCE` and `FREETRAIN_ONLINE_UX3_EVIDENCE` overrides have
been replaced by the shared `FREETRAIN_ONLINE_BROWSER_EVIDENCE` directory.
Tests are organized by [functional category](../web/tests/browser/README.md).
Use new directories for acceptance runs: the old fixed
date defaults reused historical captures. The browser harness now isolates its
default output so later runs preserve prior evidence.
