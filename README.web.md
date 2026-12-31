**World information — 31 December:** **Game → World information** shows the world's name, author and description, and the Owner can change them. They are saved with the world and shown in the slot details. **New world** fills in the name you signed in with as the author; an anonymous local player has none. A world without a name is now **Nameless** (**ななしさん**, ExAV's default, in Japanese). Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Protocol notes](protocol/README.md#world-information-additive).

**WebGL2 map — 26 December:** [Map rendering](doc/developer/web-map-rendering.md). The live map now draws with WebGL2, which keeps panning and running trains smooth in Safari and Firefox. Without WebGL2 or a GPU it falls back to Canvas 2D by itself, and `/?renderer=canvas2d` asks for Canvas 2D.

**Trains glide over the map's edge — 27 December:** [Leaving the map](doc/developer/smooth-train-feasibility.md#leaving-the-map--27-december-2026). A train now slides off the map car by car, and back onto it, instead of jumping voxel by voxel until it is gone. Movement times, fares and saves are unchanged. Save 16 and Protocol 20 keep their numbers; deploy the server and web build together, or trains keep jumping at the edge.

**Trains leave at the map's edge — 27 December:** [Map edge](doc/parity/parity-fleet-movement.md#map-edge). Trains now leave the map only at its actual edge. ExAV also sent them outside in the top and bottom rows that its own window hides, so on small maps trains vanished from track you could see. The rule is the same for imported ExAV worlds. Where a track ended at ExAV's edge, the import report's summary lists it; extend the track to the actual edge to send trains off the map again. Trains that are outside in an existing save come back as usual.

**Hard bankruptcy — 26 December:** **Game → Settings → Options → Bankruptcy** has a new check box, **Continue game after bankruptcy**. It is on by default, which is ExAV's behavior. When the Owner clears it, the game ends as soon as funds reach zero: the clock stops and every player sees **Game Over**, with **Load game** and **New world** (Owner only) and **Leave game**. The rule belongs to the world and is saved with it. Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Hard bankruptcy](doc/parity/parity-economy-bankruptcy.md#hard-bankruptcy-26-december-2026).

**Menu labels — 25 December:** [Menus](doc/parity/parity-workflow-menus.md). Menu items now use ExAV's own names, such as **線路工事** (Lay track), **駅工事** (Build station), **建物総合** (Buildings), **ダイヤ設定** (Diagram settings), **銀行** (Bank) and **証券会社** (Stock market); English follows FreeTrain SE. The tool strip, task cards and most panel headings keep their names. **Save image of entire map** moved from Help to the top of the Game menu, and View follows ExAV's order. Web only.

**Default departure bell — 25 December:** **Settings → Music & sound effects → Default departure bell** now belongs to the world. It rings at every platform without a bell of its own, and only the Owner can change it; it replaces the local bell preview that was there. A platform follows the default until you choose a bell for it in its properties, where the standard bell can also be chosen explicitly. ExAV has only the per-platform choice. Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Departure bells](doc/parity/parity-departure-bells.md#the-worlds-default-bell).

**Compact live updates — 23 December:** Running trains, car positions, the scheduled queue and share prices are now sent to browsers as small changes instead of complete rows. On a long-played 1500×1090 map with 96 running cars, an average update fell from 180 KB to 13.5 KB. Departure bells wait for the next regular update, up to 0.2 seconds. This is **Protocol 20** (see the [protocol notes](protocol/README.md#protocol-20-compact-train-traffic)): deploy the server and web build together; older clients get HTTP 426. Save 16 is unchanged.

**Compact city heat — 21 December:** Saves now store the city's land-value heat compactly. Its three grids were the bulk of a large map's save and grew to tens of MiB as heat spread, until a long game on a 1500×1090 map could no longer be saved. They are now a few MiB at most, saved exactly, and counted separately from the 16 MiB limit on the rest of the world. This is **Save 16** (see the [protocol notes](protocol/README.md#save-16-compact-city-heat)): Save 15 files are refused, and Protocol 19 is unchanged. A failed automatic checkpoint no longer stops the server; players see it in the news ticker.

**P9 integrated acceptance — 16 December:** [Workflow acceptance](doc/parity/parity-p9-acceptance.md) closes P9 for the bundled game in the browser. Every menu, toolbar and dialog action from ExAV now leads to a working panel, tool or dialog, or has a recorded reason why not. The English and Japanese player manual matches the game. A new automated check confirms that every control in every panel has an accessible name; it found one small fix in the building catalog. The save, import and recovery chapters of the manual are finished in P10. Protocol 19 and Save 15 are unchanged.

**Parked cars — 16 December:** [Road accessories and cars](doc/parity/parity-road-extensions.md#stretch-road-cars-delivery). **Road → Cars** (自動車, shortcut P) places decorative parked cars, trucks and buses on roads, free, from a new bundled original set: seven vehicles, each facing either way in either lane, in eight colours. Choose a type in the catalog and a colour, then point at a road. Remove takes only cars; removing a road removes its cars; track or road that would make a level crossing under a car is refused. Cars never move. This is **Protocol 19 and Save 15**: older clients get HTTP 426, Save 14 files are refused, and the bundled catalog hash changed.

**Music & sound — 15 December:** [Audio policy](doc/web-audio-policy.md). **Game → Settings → Music & sound** (音楽・効果音) now holds every audio setting in one panel. **Music** is None, **Ambient** or **Choose track**. Ambient repeats a random piece for 2, 3 or 4 minutes, finishes the current pass, then rests before choosing another. Choose track loops the track picked in a drop-down and shows its composer. A music volume slider follows. **Sound effects** has the on/off switch that used to be in the Game menu, a new volume slider for the effects and departure bells, and the departure bell preview that used to be in Settings. Everything is kept per browser.

**P9-HELP player manual — 13 December:** [Manual site delivery](doc/parity/parity-manual-site.md). The English/Japanese player manual is a small, phone-friendly site built separately from the game. **Game → Help** opens it in a dialog; a new-tab link opens the current chapter directly. The [manual README](web/manual/README.md) lists its components, build command and GitHub Pages setup. The first edition uses general task instructions and one schematic, with no UI screenshots. P10 historical import and recovery instructions remain to be added when those workflows are delivered.

**Menu tidy-up — 9 December:** [Menus](doc/parity/parity-workflow-menus.md). Menu items that led to the same place are now one item. **Railway → Stations** includes the footbridge, and **Speed limits** includes its three sections. **Construction → Road construction** includes road accessories and cars. **City buildings** includes half-voxel buildings and the soccer stadium. **Modify terrain** includes rectangles and terraces, and **Land and ground cover** includes ground cover and land trading. Choose the mode inside the task, as before. **View → Train information** (also ExAV's Train tracking) opens its own panel, where you pick a train, see its details, and move to or follow it; the View panel no longer has a train section. Show electric poles and Height cut are in **Game → Settings → View**, and Test train colors is in **Settings**. View → Map is gone because there is only one map view; Ctrl+M still focuses the map. Protocol and saves are unchanged.

**P9-15 English/Japanese localization — 9 December:** [Localization closure](doc/parity/parity-workflow-localization.md). Game terms now read the same in every panel, from a checked EN/JA glossary. Four English labels changed: the funds readout says **Funds** (not Cash), the third speed-limit level is **High** (Low / Medium / High; the clock's Fast is unchanged), and the Trains pages are **Buy trains** and **Owned trains**, as their Railway menu items. The bank counter's term choices (1 yr 5% …) no longer break one letter per line on narrow screens. Every panel, task card and dialog was checked in English and Japanese at desktop and phone widths.

**P9-14 settings and options — 8 December:** [Settings and options closure](doc/parity/parity-workflow-settings.md). Every option in ExAV's options dialog now has a home. **Game → Settings → Settings** holds the game message display and the bankruptcy rescue amount. **Game → Settings → View** holds electric poles, trees and drawing ranges, then **Station names** and **Train names**, each with a font, a size in points (8–16, as ExAV's font dialog) and a colour, and a black sample. The defaults are ExAV's: station names on at 10 pt in white, train names off at 8 pt in yellow, poles on. Every choice applies at once and is kept in this browser for every role, including **Show electric poles**, which used to reset on each load. If the browser refuses to store a choice, it still applies until the page is reloaded and the panel says so.

**P9-13 content diagnostics and About — 8 December:** [Content diagnostics, About and support](doc/parity/parity-workflow-diagnostics.md). **Game → Installed plugins** (プラグイン一覧) lists the content the server runs: the bundled set and any optional sets, with their versions, catalog hashes and notices, then every plugin with its name, author, version, contact, content set and dependencies. Choose a column heading to sort, and again to reverse. **Game → Help → About FreeTrain Online** shows the build, protocol, save format and content identity, the FreeTrain, FreeTrainEx and FreeTrainEx-Av copyright lines and the LGPL notice. Its **Credits** and **License** buttons replace the separate Help menu items, and the connect dialog's About button replaces its Credits and License buttons. When the server rejects an uploaded save, **Save and restore** now says what the save needs: its format, its world rules and each required content pack, marked installed or not. Nothing is replaced.

**P9-12 inspectors — 8 December:** [Remaining inspectors](doc/parity/parity-workflow-inspectors.md). With **Inspect** chosen, right-click a station to open its information; right-clicking anything else does nothing, as in ExAV. **View → Land value inspection** (地価の検査) shows the land value of the ground under the pointer; on a phone, tap the map. **Construction → Road → Accessories** and **Cars** open Road construction on its (empty) accessories and cars list. The English inspector's "Owner" label no longer breaks inside the word.

**P9-11 category tree — 8 December:** [Category tree](doc/parity/parity-workflow-categories.md). The Building catalog's **Category** field is now a tree, like ExAV's 建物類別一覧 window. It holds Railway, Road and Construction, their categories, and below **City buildings** and **Ground cover** their source groups, such as *Half-voxel buildings › Old houses*. Each node shows how many cards it has. Use the arrow keys or tap to move through it. **Show all** (全表示) off hides nodes the search leaves empty. A ● marks where your current choice is. **View → Building catalog** opens the catalog with the tree ready. On a phone, choosing a node closes the tree so its cards show.

**Tool strip icons and train buttons — 8 December:** the left tool strip uses ExAV's own toolbar icons, redrawn as sharp vector art, plus new icons for Inspect (a pointing hand), Road and Land (a spruce). The single Trains button is now ExAV's three train buttons, **Train placement**, **Train trading** and **Diagram settings**. Each opens the Trains panel on its own page (Owned trains, Buy trains, Controller manager), and pressing it again closes the panel. Click the **game time** in the command bar for ExAV's three day/night buttons (Follow clock, Always day, Always night); they share their setting with the View panel's Day and night choice. See [P9-03-A12/A13](doc/parity/parity-workflow-menus.md) and [P9-05-A07](doc/parity/parity-workflow-appearance.md).

**Tool strip — 8 December:** the left tool strip now follows ExAV's toolbar and has 12 buttons instead of 19. **Special rails** replaces the Bridge, Girder viaduct, Tunnel and Train garage buttons and opens the kind you last chose in the Building catalog (Bridge at first). **City buildings** also covers the soccer stadium. Signals, electric poles and speed limits no longer have buttons. Every one of these still opens from its Railway or Construction menu item, its catalog cards and its letter (B, V, U, H, K, F, E, L). See [P9-03-A11](doc/parity/parity-workflow-menus.md).

**P9-10 catalog completion — 8 December:** [Catalog completion](doc/parity/parity-workflow-catalog.md). Every construction choice now comes from the **Building catalog**: platforms (with their direction), passage materials, speed limits, electric poles, the four special rails, road styles (with their preview patterns), ground cover, fences and the special structures join stations, signals, accessories and city buildings. A task shows its current choice and **Choose from catalog** opens the right category; picking a card opens its task. Half-voxel buildings choose their side on the card, and **Random design** picks a random design of a card after each placement. The Trains panel keeps the train you were browsing, its length, search and filters when it closes. Protocol and saves are unchanged.

**P9-09 sound effects — 8 December:** [Sound effects](doc/parity/parity-workflow-sound.md). The game plays ExAV's three effect sounds: construction sites as they rise, trains as they move, and a purchase sound when you buy, place or withdraw a train. Construction and trains are heard where you can see them on your map, whoever built or runs them; the purchase sound is only for your own trains. **Settings → Sound effects** (also the on/off switch at Game → Settings → Sound effects) turns them and the departure bells on or off; it is on by default, kept per browser, and replaces the old *Enable sound* button. Browsers only allow sound after you click or press a key, so sound starts then. Protocol and saves are unchanged.

**P9-08 messages and news ticker — 8 December:** [Messages and error presentation](doc/parity/parity-workflow-messages.md). Settings has ExAV's **Error message display**: show errors in the status line for 1–10 seconds (3 by default), or as message boxes that stay until you press OK. Errors make no sound; an error icon and a screen-reader announcement mark them. A **news ticker** to the left of the zoom buttons shows the latest message with its game time; click it to scroll through earlier ones. It collects rejections, connection problems, clock halts and the bank, rescue and market notices, and **Show news ticker** in Settings hides it (on by default; kept per browser). If the game itself hits an unexpected error, a message with **Details…** opens a copyable error report for bug reports. Protocol and saves are unchanged.

**P9-07 train tracking and minimap — 7 December:** [Train tracking and map navigation](doc/parity/parity-workflow-tracking.md). A **minimap** above the zoom buttons shows the whole world, with a white frame around the area the map shows. Click, tap or drag on it to move the map there, or focus it and use the arrow keys (Shift for bigger steps) and Home. The folded-map button folds it away; on phones it starts folded. Turn it off entirely with **Show minimap** in the View panel; the choice is kept per browser and is on by default. View → Train tracking now opens the View panel at its train list. A followed train is followed again after a lost connection comes back, and moving the map with the minimap stops following, as dragging does. Protocol and saves are unchanged.

**P9-06 map view options — 7 December:** [Map view options](doc/parity/parity-workflow-map-view.md). The View panel's **Height cut** slider now uses ExAV's labels: None (なし) shows every level, Surface (地表) cuts at the water level, and other levels count from the water. On the map, Shift+wheel or Alt/Option with − / + steps the cut one level; the plain wheel and keys still zoom. Drag with any mouse button or one finger in any tool to pan once the pointer has moved more than 5 pixels; hold Ctrl or Shift to pan twice as far, or both for four times. Two new View switches, **Show trees** (on by default) and **Show drawing range (debug)** (off by default), are kept per browser.

**P9-05 day, night and seasons — 7 December:** [Appearance modes](doc/parity/parity-workflow-appearance.md). In the View panel, **Day and night** offers Follow clock (the default), Always day and Always night, and **Season** offers Follow calendar (the default) or Always spring, summer, autumn or winter. These replace the Night and Winter switches. Following the clock, the map turns to night at 18:00 and back to day at 06:00, and a new season appears at 06:00 on its first day, as in ExAV. Building and train previews change with the map. Every player chooses for their own browser, including Observers; the choice is remembered after a reload and never affects other players or the saved game. Protocol and saves are unchanged.

**P9-04 clock speeds — 7 December:** [Clock speeds and fast mode](doc/parity/parity-workflow-clock.md). The Time button pauses and resumes, and its ▾ chooses Pause, Slowest, Slower, Slow, Normal, Fast or the new Fastest (8×), with the current one checked. Choosing a speed also resumes a paused game. Only the Owner changes the speed; Operators can pause and resume. The Japanese game clock now reads like ExAV's (`1年4月1日(土)  8時00分`). Wire **protocol 18**; saves are unchanged.

**P9-03 menus and shortcuts — 7 December:** [Menu, toolbar and shortcut equivalence](doc/parity/parity-workflow-menus.md). ExAV's seven menus now sit under four command-bar menus: Game (File, Settings, Help), View, Railway and Construction (Road, Construction). Each keeps ExAV's item order, and narrow screens get one Menu button listing the four. Every tool strip task has a menu item that opens the same task. Items such as Footbridge, Ground cover, Land trading, the terrain scopes, the three speed-limit sections and the Trains pages open in that mode. Ctrl+Q leaves the game and Ctrl+M focuses the map. The bank and securities logos that ExAV shipped but never showed appear beside Bank counter and Stock market. No simulation, protocol, save or content change.

**P8 integrated acceptance — 6 December:** [Economy acceptance](doc/parity/parity-p8-acceptance.md) closes bundled browser/portable economy scope. Reports, histories, the balance sheet, bankruptcy, subsidiaries, the bank, the stock market and the soccer stadium match independent models, including across save and reopen. Every registered contribution is implemented or has an owner decision. The [P8 economy handoff](doc/parity/parity-p8-economy-handoff.md) gives P9 the economy action map and help facts, P10 the desktop economy import obligations and P11 the capacity findings. P8-26 capacity stays partial and moves to P11; Save 14/protocol 17 and limits are unchanged.

**P8-27 economy delivery audit — 6 December:** [Economy content, distribution and bilingual reconciliation](doc/parity/parity-economy-delivery.md) binds all 13 economy declarations, 10 operations, 325 source controls, 43 decisions, 122 stock records, 15 clock registrations, 898 source literals and 141 catalog strings to current implementation and runtime witnesses, with English and Japanese wording checked. Two converted menu icons (bank, stock market) are not drawn and go to P9. Save 14/protocol 17 are unchanged; P8-26 measurements moved to P11; P8 acceptance is linked above, and P9, P10 and P11 findings remain.

**P8-25 economy recovery — 6 December:** no new controls. The bank, stock market, subsidiary market and stadium now survive restarts without a change in the result. Closing the server normally, killing it, restoring a backup and reopening a saved game around a stadium game, a company listing, a stock update or the April 1 year end all lead to the same world, minute for minute, as an uninterrupted game. Loan and deposit due dates are checked on a shorter-term test world against an independent calculation. Corrupt, mismatched or oversized saves are refused and leave the running game and your saved files unchanged. See [economy continuation](doc/parity/parity-economy-continuation.md).

**P8-24 economy multiplayer and rollback regression — 6 December:** no new controls. Banking, stock trading, subsidiary trades and the stadium now have a regression suite for players sharing one game. Observers cannot trade, and only the Owner changes the bankruptcy rule. Two players who review the same bank, share, company or stadium offer get one result and one "stale" refusal, never a double booking. A reply that is lost on the way is replayed rather than executed twice, even after the market has closed. A failure in any of the eleven economy timers (loan and deposit dates, stock updates and every stadium event) leaves the world exactly as it was a minute earlier. See [economy regression](doc/parity/parity-economy-regression.md).

**P8-23 integrated economy — 6 December:** no new controls. The bank, stock market, subsidiary trading and soccer stadium now run together in one city across the April 1 fiscal year end. Its sales report, balance sheet, bankbook, stock holdings and stadium results match the figures worked out independently. At April 1 each category's year moves into **Last year**. See [integrated economic scenario](doc/parity/parity-economy-integrated.md).

**P8-22 registration closure — 6 December:** no new controls. Every feature the original game registers through its plug-ins now works in the browser or has a named owner decision: Manual driving stays removed, background music stays deferred, and the debug window stays excluded. Railway, road and subsidiary costs and sales, including train resale, show in the sales report under the same categories as in the original game. The game manual will be a separate website that also fits small screens, so the game can show it in a dialog. See [registered-contribution closure](doc/parity/parity-economy-registrations.md).

**P8-21 balance sheet — 6 December:** **Balance sheet** in the Game menu now values what your company holds. Asset value adds up your funds, bank deposits, stocks at today's price, owned subsidiaries at their market price, owned land at what selling it would earn and trains at what selling them would earn. Liabilities are your bank loans, and net position is the difference. The original game only showed sample figures here, so the panel is marked as a port adaptation. Every role can read it, and it updates as the game runs. See [computed balance sheet](doc/parity/parity-economy-balance-sheet.md).

**P8-20 stadium passengers — 6 December:** a soccer stadium now fills nearby stations after each game. From one to three hours after kickoff, every station within 20 cells shares a third of the audience, with no upper limit; at other times the stadium supplies 10. Run a train through such a station after a game to carry a packed crowd and earn its fares. The crowd also counts in the station's transport logs, which city development reads. Station information shows the current demand and waiting passengers. See [stadium passenger service](doc/parity/parity-economy-stadium-service.md).

**P8-19 stadium properties — 6 December:** select a finished soccer stadium with Inspect to open its properties, as in ExAV's stadium dialog. You can name the stadium and the team. The panel lists recent results (date, opponent, score, attendance) and upcoming games. It also shows the season's wins, losses and draws and the team's strength and popularity. Boost team PR and Reinforce the team cost ¥10,000,000 each, after a review and Confirm. Names are shared by all players. A name you are editing is kept while games are played; if another player renames the stadium first, you are told to start again. Observers can look but not change anything. All text is in English and Japanese; the 18 opponent teams keep their Japanese names, and English shows parody names built on the real cities (nine of them, such as Osaka Gophers and Urawa Mets, return from the old English release). See [stadium properties](doc/parity/parity-economy-stadium-properties.md).

**P8-18 soccer seasons — 6 December:** a finished stadium now plays its seasons as in ExAV. It holds four weekend games, then one game a week. Games played in December skip ahead to March. Each game draws an opponent, a score and an attendance. The stadium pays ¥40,000,000 per game and earns ¥2,000 per spectator under the soccer team account. Spectators reach nearby stations after the match. Strength and popularity fall every 30 days, and the season record resets each January. Three seeded worlds were run for more than two seasons each and matched an independent model game by game. Saves continue exactly. Team properties and results come in the next step. See [stadium seasons](doc/parity/parity-economy-season.md).

**P8-17 soccer stadium — 6 December:** choose **Soccer stadium** on the toolbar (shortcut K) to build a 10 × 6 stadium on level ground. Starting construction costs nothing; when the stadium is finished it pays its ¥330,000,000 price under the soccer team account, schedules its first four weekend games and starts sending passengers to stations within 20 squares. The same tool's Remove mode demolishes a finished stadium for ¥30,000,000, as ExAV does, and ends its games. Team properties and season results come in the next steps. See [stadium construction](doc/parity/parity-economy-stadium-construction.md).

**P8-16 stock market and holdings — 5 December:** open **Stock market** from the Game menu to see every listed company grouped by sector, with its price per share, the change since yesterday, a daily or monthly price chart, and your holding. Choose a company to buy or sell: the commission and total update as you type, and Buy or Sell checks the market and trades only after you confirm. The market now trades only on weekdays from 09:00 to 17:00 (an owner decision; ExAV traded at any hour); outside those hours the panel shows when it opens. **Stock holdings** lists what you own with its book cost, market value and gain, and opens the market on a holding. Market news lists the newest 16 economic events, and an event about a company you hold, or about the whole economy, shows a notice for everyone. Saves now use Save 14 (protocol 17); Save 13 files are no longer accepted.

**P8-15 stock trading rules — 5 December:** you can now buy and sell shares in the listed companies, in units of 100 shares at the current price, at any hour (as in ExAV the market status is only a label). Each trade pays a 1% commission and moves the company's price by the traded share of its stock; your average cost includes the commission and is kept when you sell. Trades are booked under Others. A purchase is limited to what the MAX button would allow with your current cash, and a trade whose price has moved since you checked it (another player traded, or the three-hourly update repriced it) must be checked again. As an owner-approved correction, very large trades no longer overflow. The stock market and holdings panels arrive in P8-16. See [stock trading](doc/parity/parity-economy-stock-trading.md). Protocol 16 and Save 13 are unchanged.

**P8-14 stock market simulation — 5 December:** the stock market now runs. Every railway world opens ExAV's stock market on its first running minute: business-type and company trends, six-hourly price updates (01:00 and 04:00 slots), daily and monthly price candles, month-start company accounts and the nine economic events, all drawn in the original order from the world's saved random streams. Prices follow an independent model exactly for more than a year. A save continues exactly, and a failed minute rolls back whole. There is still no stock panel or trading (P8-15/16) and no event news. Save 13 and protocol 16 are unchanged, and saves from P8-13 open their market on their next minute. See [stock simulation](doc/parity/parity-economy-stock-simulation.md).

**P8-13 stock market data — 5 December:** the bundled catalog now carries ExAV's stock market data: 39 business types, 71 listed companies and 9 economic events, in the original load order, ready for the stock market's simulation. Nothing in the game uses it yet, and there is no new panel. Sector and company names have English names (the fictional companies are romanized). See [stock market content](doc/parity/parity-economy-stock-content.md). **The bundled catalog's identity changed**, so saves and checkpoints made with the previous build are refused as incompatible (the format is still Save 13 and protocol 16). Rebuild the server and client together.

**P8-12 bank counter and bankbook — 5 December:** **Game ▸ Bank counter** (銀行窓口) has ExAV's four tabs: **Borrow** for 1, 3 or 5 years up to your limit, **Repay** selected loans, **Fixed deposit** (with 95/75/50/25% of funds) and **Cancel deposit** now or at maturity. Each shows the term, rate and interest first and acts only after you confirm; an amount above the limit, your funds or what you owe is reduced with the original message. The counter is open on weekdays from 09:00 to 17:00 and shows when it next opens. **Game ▸ Loans and deposits** (借入金・預金一覧) lists every loan and deposit with its dates, rate, current amount and amount at maturity. Thirty days before a loan is due, every player sees a dismissible notice. Observers can look but not transact. See [bank counter and bankbook](doc/parity/parity-economy-bank-counter.md). Protocol 16 and Save 13 are unchanged.

**P8-11 bank rules — 5 December:** every world now has ExAV's bank. On weekdays from 09:00 to 17:00 you can borrow for 1, 3 or 5 years, up to 5,000,000,000 minus what you owe; repay selected loans early; put money into a fixed deposit for 1, 3 or 5 years; and cancel a deposit now or at maturity. Rates and interest follow ExAV, all under Others. Loans fall due and deposits mature or renew on schedule, even when the bank is closed. As owner-approved corrections, a loan repaid early is no longer charged again at its due date, a cancelled deposit no longer renews or pays out twice, and the debt total no longer goes negative after a full repayment. The counter and bankbook panels arrive in P8-12. See [the bank](doc/parity/parity-economy-bank.md). Protocol 16 and Save 13 are unchanged.

**P8-10 subsidiary trading — 4 December:** **Game ▸ Subsidiary trading** (子会社売買) lists the companies your railway owns (**Own companies**, 自社) and the companies for sale (**Other companies**, 他社, newest first), with each company's valuation, profit, sales and expenses. **Go to** shows the building on your map and **Details** opens it in the inspector, which now also shows whether a building is your subsidiary and its valuation. **Buy** and **Sell** check the current price and trade only after you confirm. If someone else trades the company or it is repriced first, you are asked to check it again. Lists update live for every player. Observers can look but not trade. See [subsidiary trading](doc/parity/parity-economy-market.md). Protocol 16 and Save 13 are unchanged.

**P8-09 subsidiary market rules — 4 December:** every city now has ExAV's subsidiary market. When a company that you do not own is repriced (every 14–28 days), it has a one-in-ten chance to go on sale; a company on sale leaves the market at its next repricing. You can buy a company on sale and sell one you own at its current market price, booked under Subsidiaries. A building you own is protected from development, and selling it removes that protection (half buildings stay protected). As an owner-approved correction, a company's price is now its current valuation; in ExAV it grew at every repricing. The market panel arrives in P8-10. See [the subsidiary market](doc/parity/parity-economy-subsidiaries.md). Protocol 16 and Save 13 are unchanged.

**P8-08 bankruptcy settings — 4 December:** Settings ▸ **Bankruptcy** (破産) has the source's two options. **Show a message on bankruptcy** is a setting of each browser. **Funds added automatically on bankruptcy** (¥10,000,000,000, ¥100,000,000,000 or ¥1,000,000,000,000) is a rule of the world that only the Owner applies; it affects later payments only. Each payment that needs a top-up shows one dismissible notice to every player who has the message on, giving the number of top-ups. See [bankruptcy settings and notification](doc/parity/parity-economy-bankruptcy.md). This is **protocol 16**: update the server and the browser client together. Save 13 is unchanged.

**P8-07 sales histories — 4 December:** the sales report's **Past 30 days** (過去30日) and **Past 12 months** (過去12ヶ月) buttons open the 30-day and 12-month sales histories, with Sales/Expenses/Balance modes and a separate per-browser category list for each history. They update live on any booking and at midnight. See the [daily and monthly histories](doc/parity/parity-economy-history.md). The read-only `/api/economy/account-history` query is additive within protocol 15; Save 13 is unchanged.

**P8-06 sales report — 4 December:** Game ▸ **Sales report** (売上レポート) shows funds, bank borrowings, and each account category's sales, expenses and balance for today, yesterday, this/last month and this/last fiscal year (April 1). It updates live on any player's booking and at midnight. Each browser chooses its own displayed categories. See the [account summary report](doc/parity/parity-economy-report.md). The report adds the read-only `/api/economy/accounts` query within protocol 15; Save 13 is unchanged.

**P8-05 economy saves and transport — 4 December:** [Economy transport](doc/parity/parity-economy-transport.md) saves and publishes the subsidiary market, bank, stock market and stadiums, and live games accept them. **Saves are now Save 13 and the wire is protocol 15**; Save 12 files and checkpoints are rejected without conversion, so back them up before deploying (worlds without economy state differ only in the version). A read-only economy quote (`/api/economy/preview`) and the stadium reinforce/PR command (`investStadium`) are server-side only; no economy panel exists yet.

**P8-04 economy scheduler — 4 December:** [Economy scheduler](doc/parity/parity-economy-scheduler.md) runs stadium seasons, bank maturities and warnings, and subsidiary market listing on the shared clock, in source order, with source draws and bookings. Removing an owner cancels its economy timers in the same step. This is still detached: saves, the wire and live sessions do not carry economy state yet (P8-05). Save 12/protocol 14 are unchanged.

**P8-03 economy state — 3 December:** [Economy state](doc/parity/parity-economy-state.md) adds the fifth account genre (サッカーチーム). **Saves are now Save 12 and the wire is protocol 14**; Save 11 files and checkpoints are rejected without conversion, so back them up before deploying. Detached subsidiary-market, bank, stock and stadium state is defined and validated, but nothing in the game uses it yet.

**P7 integrated acceptance — 1 December:** [City acceptance](doc/parity/parity-p7-acceptance.md) closes bundled browser/portable city scope: a legal mixed city grows from real producers, passenger feedback and source development rules, with every bundled family built or explicitly disposed. The [P8 handoff](doc/parity/parity-p8-city-handoff.md) names the ownership/valuation, booking, station-score/settings and special-provider interfaces. P8 economy/stadium, P10 imports, native/optional fidelity and the P11 capacity findings (CITY-CAP-002/BUDGET, browser city capacity) remain open; Save11/protocol13 and limits are unchanged.

**P7-33 city delivery audit — 1 December:** The [archived city delivery audit](doc/parity/parity-city-delivery.md) records 209 city declarations, 200 structure, ground and road recipes, 16 operations and 215 source controls at delivery. The recorded amd64 and arm64 image checks and local publish passed.

**P7-18 ricefields — 17 November:** [Ricefield authoring and calendar lifecycle](doc/parity/parity-ricefields.md)
adds both source styles to EN/JA Land and ground cover (`O`), exact rectangle
edge/corner art, the source’s successful-cell plus full-area charges, real
agricultural listeners, free removal and exact peer/save/restart continuation.

**P7-17 forest authoring — 17 November:** [P7-17 forest authoring](doc/parity/parity-forest-authoring.md) adds all18 bundled
forest treatments to Land and ground cover (`O`), with paid rectangle planting,
owned slope replanting, EN/JA source-art previews and free forest removal.
Forests retain realized scatter and source seasonal art without aging or growth.

**Account history — 29 November.** As in the source, worlds keep fixed-size per-genre
day/month/fiscal-year totals instead of an ever-growing ledger. Save 11 retains the
newest 8,192 account entries and folds older ones into an optional baseline, so a full
journal no longer stops the clock or construction. Protocol 13 makes the live journal
cursor the last booked sequence. [Account contract](doc/parity/parity-railway-booking.md)

**Live performance — 28 November.** Protocol 12 sends keyed mixed-state changes.
The live projection carries cash and a journal cursor. Save 11 retains the
journal and heat buffers. Deploy the matching server and web build together.
[Contract, verification and measurements](doc/developer/web-live-performance.md)

**P6 integrated acceptance — 11 November:** [Station/passenger acceptance](doc/parity/parity-p6-acceptance.md) closes bundled browser/portable scope with controlled population supply. [P7/P8 handoff](doc/parity/parity-p7-p8-station-handoff.md) specifies provider/listener/effect and booking/statistics consumers. Every bundled station definition now has EN/JA construction and exact reopen evidence. P7 city producers, P8 economy, P10 imports and native/optional/P11 performance gates remain open; Save10/protocol9 and limits are unchanged.

**P6-27 delivery audit:** The [archived station delivery audit](doc/parity/parity-station-delivery.md) records 99 declarations, 149 platform, passage and stair selectors, 12 operations and 78 source controls at delivery.

**P6-23 station information:** [Information, Station List and stop diagnosis](doc/parity/parity-station-information.md) adds Game → Station list and live picked station/platform information in EN/JA. The sorted list retains stable IDs through renames, offers Move and properties, and updates today/yesterday boarding, alighting and train calls. Read-only authoritative queries distinguish demand from waiting and show source averages, host/stop-index problems, Pass, forwarding and zero supply. Existing station labels remain local; midnight and exact reopen retain the same state.

**P6-22 station timetables:** [Shared station/controller evidence](doc/parity/parity-station-controllers.md) adds TAT configuration to picked stations and connected platforms. Platforms share the resolved station location, including chained connections; real stops re-resolve the current train/group controller. EN/JA workflows cover independent stations, timetable companion files, live reassignment, peer removal/rebuild and exact save/checkpoint continuation.

**P6-21 passenger service:** [Complete two-station browser scenario](doc/parity/parity-passenger-service.md) constructs real stations/platforms, buys and deploys a train, and verifies Simple stops, 150% packed occupancy, exact fares, zero supply and host reconnection in EN desktop/eastbound and JA narrow touch/westbound workflows. Two peers and save/reopen/checkpoint replay retain exact successors. Supply is explicitly controlled; city producers remain P7.

**P6-20 departure bells:** [Committed events and local playback](doc/parity/parity-departure-bells.md) deliver the selected platform bell once to eligible live peers, after state publication. Gesture, local sound, visibility and viewport settings gate playback; duplicate receipts/delivery and join/reconnect/reopen cannot replay history. Six independent previews remain available; BGM stays deferred. Current wire: protocol9; saves: Save10.

**P6-19 real yard service:** [Yard dispatch and fleet integration](doc/parity/parity-station-yards.md) connects actual slim/wide platform stops to each train's current shared controller and resolved station. Simple waits 30 minutes, unloads on its first positive call and boards on departure from current controlled catchment demand. Station logs, passengers, fares, movement occupancy, costs and callbacks publish atomically and continue through Save10/protocol8 reopen. Departure audio is delivered by P6-20; constructible city demand remains P7.

**P6-16 demand boundary:** [Population providers and catchment](doc/parity/parity-station-demand.md) implement all42 source tables, nested/calendar queries, ordinary/special sharing and actual-owner listener lifecycle. Controlled inputs and separate asymmetric listener edges survive Save10/protocol8 and peer restart. Constructible city sources remain P7; hourly statistics and passenger arithmetic are delivered by P6-17/18.

**P6-14 cosmetic passages:** [Passage construction](doc/parity/parity-passages.md) adds concrete, brown wood and green wood with free authoritative previews, Place/Remove and EN/JA coordinate/map workflows. Source endpoint and neighboring-width rules retain exact appearance through saves and peers; logical station connections and passenger service remain unchanged. Empty source paths create no floating rails.

**P6-13 wide-platform tracks:** [Lane editing and safe demolition](doc/parity/parity-platform-lanes.md) adds either track from the platform inspector, with a free authoritative preview and confirmation in EN/JA. Removing a lane restores normal rails and preserves accessories and speed limits. Moving/waiting trains prevent occupied lane/platform demolition; station removal preserves its platforms and trains while disconnecting hosts. Both/one/no-lane states survive exact peer reopen and restart.

**P6-12 platform properties:** [Platform editing and logical connections](doc/parity/parity-platform-properties.md) adds independent names, authoritative host selection/disconnection, resolved stations and exact per-platform bell choices to the inspector in EN/JA. Dirty drafts survive peer conflicts until Reset; local bell preview never submits properties. Save10/protocol8 retain exact names, host graphs and bell IDs. Wide-only lane controls now support P6-13 track changes; passenger service and departure events remain later P6 work.

**P6-11 station hosts:** [Host discovery and graph continuation](doc/parity/parity-station-hosts.md) connects newly constructed slim/wide platforms to actual stations using the source range and an explicit stable station-ID choice. The detached domain supports connected-platform parents, recursive disconnection and reparenting; removal/rebuild does not rehost existing platforms. EN/JA help, peer graphs and exact save/restart retain Save10/protocol8. Connection editing is now available through platform properties; passenger service remains a later P6 step.

**P6-09/10 playable platforms:** [Slim platforms](doc/parity/parity-thin-platforms.md) and [wide platforms](doc/parity/parity-wide-platforms.md) add roof choices or one/two yard lanes, four directions, length 1–100, EN/JA map/coordinate placement, exact previews, rail attachment/restoration, free confirmed removal and daily upkeep. [Station buildings and name editing](doc/parity/parity-station-browser.md) remain available.

**P5-26 moving-fleet integration:** [Cross-tool and lifecycle regression](doc/parity/parity-fleet-cross-tool.md)
uses purchased three-car trains to verify construction protection, source-specific
skips and charges, peer movement, stale previews, receipts and replacement. It
also fixes missing car pixels/picks after offscreen movement and panning.

**P5-25 train information and colors:** [Information, local tracking and color settings](doc/parity/parity-train-information.md)
add a nested train selector under **View**, actual state/capacity/passengers and
shared controller details. **Move to train** frames once; **Follow train** follows
the current head through movement, reversal and Outside return. Panning stops
following; zoom preserves it. View also offers local train-name visibility, font,
size and color. **Settings → Color-test train settings** previews seven templates
by day/night and copies/exports `colorMap` XML. Confirmed Apply saves a shared
world-local palette for all color-test trains; preview/export stays local.

**P5-10 purchase and owned stock:** [Bilingual trading workflows](doc/parity/parity-fleet-browser.md)
now provide Game → Trains, source previews/search, authoritative purchase/sale
quotes, owned inventory and revision-fenced names. Deployment controls remain P5-11.

**P5-09 moving stock art:** [Exact car poses, occlusion and picking](doc/parity/parity-moving-stock-art.md)
now render deployed stock through the live terrain/rail scene, with curve/ramp
offsets, reversed formations, stable car inspection and retained redraws.
Deployment browser controls remain P5-11.

**P5-06 trading domain:** [Atomic purchase, inventory and resale](doc/parity/parity-fleet-trading.md)
now quote exact formations/quantities, create timestamped stock and book purchases
or resale revenue with durable fleet/callback cleanup. Browser trading controls are delivered by P5-10; deployment controls remain P5-11.

**P5-05 fleet foundation:** [Save10/protocol8 fleet persistence and transport](doc/parity/parity-fleet-transport.md)
add complete fleet/controller/group graphs, location-keyed harbor data and explicit
callback queues. Save8 is retired; train commands and movement retain their P5 owners.

**P4-05 mixed infrastructure:** [Save10/protocol8 mixed persistence and dispatch](doc/parity/parity-railway-persistence.md)
now preserve railway components, booking and shared allocator alongside terrain.
Save1–7 are unsupported and preserved under the current-format-only policy.
[P4-07 construction](doc/parity/parity-railway-construction.md) now validates actual terrain, reclamation and automatic piers,
and stages source-priced normal-rail build/removal atomically.
[P4-08 rendering](doc/parity/parity-railway-rendering.md) displays saved rails and piers through bundled art,
terrain cuts and English/Japanese inspection.
[P4-09 Track](doc/parity/parity-normal-rail-tool.md) now builds/removes normal routes:
choose a start point, move the pointer for a live route preview, and click the
endpoint to build the complete route. Shift-click adds intermediate nodes, up to 10 points including the start
and end; Shift-click an existing intermediate node to remove it. Click or Shift-click the start
node to close and build a legal loop. XY coordinates, automatic start-level detection and a manual height are
also supported. Coordinate entry retains the preview and Confirm workflow.
Review exact cost/losses in the live preview before placing the route. Closest legal route compares two shortest eight-direction paths;
longer detours and roads remain future work. New worlds gain mixed railway state
on their first successful railway confirmation.
[P4-11 Slope](doc/parity/parity-slope-tool.md) adds the distinct EN/JA ramp task:
choose a cardinal uphill direction and lower base (map or keyboard), review all
eight occupied cells, actual source cost and pier losses, then confirm. Removal
resolves any member, including invisible fillers, to its whole ramp. Surface/
underground art, stored ground holes and height cuts use the same live renderer.
Flat-to-slope-to-elevated networks save and reopen exactly.
[P4-12 Bridge](doc/parity/parity-bridge-tool.md) adds the EN/JA **Bridge** task (**B**):
cardinal endpoint snapping, source begin/middle/end art, alternating top/body piers,
actual inclusive-cell booking and explicit support losses. Compatible rails stay
in place; dry land is allowed. Preview, confirm, remove and save/reopen use the
same authoritative mixed-world boundary.
[P4-13 Girder viaduct](doc/parity/parity-girder-tool.md) adds the EN/JA **Girder viaduct** task (**V**):
eight-way straight snapping, every-cell above-ground validation, four exact
before-car orientations and default piers beneath every new rail. Compatible
rails retain their identities. Preview, inclusive source booking, confirmation,
removal and exact save/reopen use the shared special-rail task. Auto selects an
elevated starting height for isolated spans; changing a draft’s height refreshes
its authoritative preview and confirmation.
[P4-15 Train garage](doc/parity/parity-garage-tool.md) adds the EN/JA **Train garage** task (**H**):
ground-level cardinal garage tracks, compatible-track replacement, exact background/foreground
art, and protected conversion back to ordinary rail. Preview explains the source's half-open
removal and repeated-subtotal billing. Trains traverse garage rails without simulated maintenance.

[P4-17 Electric poles](doc/parity/parity-pole-tool.md) adds the EN/JA **Electric poles** task (**E**):
all four bundled types, track-derived cardinal orientation, exact before/after art,
point preview/confirm, accessory replacement/removal and zero booking. View can
hide poles locally. Poles are visual accessories without simulated electrification.

[P4-16 Signals](doc/parity/parity-signal-tool.md) adds the EN/JA **Signals** task (**F**):
three-aspect and shunting signals in four directions, point placement on empty or
ordinary track, protected removal restoring normal rail, exact bundled art and
zero booking. [P5-24 signal integration](doc/parity/parity-fleet-signals.md) uses each
passing train's effective shared controller. Select a signal on the map or use
the controller manager to configure its location in a chosen timetable. Simple
passes without waiting; signals exchange no passengers. Save/reopen retains the
settings and pending waits, with no controller assigned to the signal itself.

Two more kinds of signal hold trains whatever their diagram. A **block signal** reserves the
track up to the next one before it lets a train go, and trains that wait for the same track go in the order
they came. It continues nanashi's BlockSystem plugin from ExAV 2.0.2.1, where the player marked the blocks.
A **pass-monitor signal** (nanashi's plugin from the same release) holds a train until a car stands on a linked **monitoring point**; choose *Link monitoring points*
in the Signals task to link them. While the task is open, or one of them is selected, the map shows the links and
the reserved track.

[P4-14 Tunnel](doc/parity/parity-tunnel-tool.md) adds the EN/JA **Tunnel** task (**U**):
cardinal routes through actual Mountains, mixed tunnel/ordinary rail, saved
corner restoration and source before/after artwork. Construction charges only
new cells; removal excludes the destination and preserves ordinary gap rails.
Preview/confirm, underground cuts/picking and exact save/reopen/restoration share
the authoritative mixed-world boundary. Portal selection also accepts one cell
before or inside either mountainside; automatic height can adjust by one level.
The preview shows the resolved path and actual cost before confirmation.
[P4-18 Railway accessories](doc/parity/parity-stationary-tool.md) adds **Railway
accessories / 鉄道アクセサリ (A)**: all 54 bundled decorative piers and signal
boxes, exact variant previews, ground placement and source construction sites.
Shared time advances weekday work; completion charges the source price. Whole
removal costs 500,000 per ground cell under Subsidiaries; cancelling a site is
free. Progress, callbacks and random state save/reopen exactly. These decorative
objects do not support track or control trains.

[P4-19 Speed limits](doc/parity/parity-speed-limits.md) adds **Speed limits / 速度制限
(L)**: level ranges and four-position cardinal slope sections, Low/Medium/Fast,
current-limit readouts, original icon overlays and zero-cost removal. Membership
is saved per world, rejects overlapping sections and follows Traffic-cell deletion.
View can hide/show icons locally; opening the task preserves shared time.
The [P5 handoff](doc/parity/speed-limit-handoff.json) records prior-head-location
and numeric-speed boundaries; train-motion timing remains P5.

[Building catalog](doc/developer/building-catalog.md) is available from **Game → Building
catalog**, with City buildings, Signals, Railway accessories and Stations. Browse
or search source-art cards independently, or open either building tool to show
its category beside the map. Selecting a card replaces the former object dropdown;
accessory variants are grouped into nine entries with inline variant buttons,
and signal cards offer inline direction buttons. Map targeting, preview and
confirmation stay in the building tool.
The catalog supports English/Japanese and a compact expandable phone layout.
Cards and railway object inspection show the original XML plugin author/title.

[P4-20 Cross-tool integration](doc/parity/parity-cross-tool.md) keeps terrain tools
available in railway worlds. They protect occupied cells, share the entity
allocator and preserve tunnel/terrace backups. A peer railway edit invalidates an
open terrain preview. Rail/road crossing and protected car/platform interfaces
are verified with trusted fixtures; their real gameplay remains P5/P6/P7.


[P4-24 Integrated acceptance](doc/parity/parity-p4-acceptance.md) reconciles railway
delivery and focused smoke evidence. P4 is accepted at browser/portable
infrastructure scope; the owner deferred P4-CAP-001/002 latency/completion findings
to P11 integrated performance work, including possible map-size-limit reassessment. The
[P5 railway handoff](doc/parity/parity-p5-railway-handoff.md) supplies pinned topology,
guide/zdiff, occupancy, signal/controller and speed contracts with legal witnesses;
moving-train runtime acceptance remains P5.

[P4-23 Railway capacity](doc/parity/parity-railway-capacity.md) validates the proposed
city ring modules and a connected railway-only network at1500×1090×45. The current
limits are 65,536 railway voxels and 8,192 durable accounting entries, also subject
to route, occupancy and byte admission. These are separate from future train,
station and population budgets. Rejected edits preserve the world and show
separate EN/JA railway-space and construction-history messages; reopening a save
does not reset a full history. The report records local/100ms-RTT measurements,
explicit P4 latency misses and Linux save/checkpoint restart evidence.

# FreeTrain Online

FreeTrain Online is a multiplayer-capable, bilingual reimagination of the rail and business simulation game FreeTrain by Kohsuke Kawaguchi.

The localized Svelte app connects to an authoritative C# session over HTTP and
WebSocket. Without a usable saved checkpoint, the server generates a fresh seeded
400(H)×600(V) terrain world with rolling hills, 15% sparse forest cover using
a single seeded tree type, and a random choice of dry land, a lake, a river, or a
coast. Lakes occupy roughly 3% of the map and use seeded random locations with
room for a dry shoreline. Existing saved worlds restore exactly.
You can inspect terrain, pan/zoom,
check aligned locations, run/pause/step the source-minute calendar and save/restore
with **Save 10** and protocol **9**. Construct railways, stations and platforms,
purchase/deploy trains, configure Simple/shared TAT service, exchange passengers
from controlled supply and book source-derived fares/upkeep. City population
producers remain P7 and full accounting reports remain P8.
Settings → Music & sound effects holds the sound effects switch and volume, and the world's default
departure bell (six bundled bells, set by the Owner). Its Music section plays the three original MIDI compositions as
[pre-rendered PC-98 OPNA recordings](doc/web-audio-policy.md) (owner decision,
15 December 2026): Ambient, now and then, or one chosen track looped gaplessly, with a
local choice and volume. The
earlier runtime TinySynth experiment was removed after audible pops and crackles. English/Japanese text uses a shared language registry with
separate translation files; see [adding or updating a language](doc/localization.md)
and [P2 acceptance evidence](doc/parity/parity-p2-acceptance.md).
See [P1-02 clock and scheduler](doc/parity/parity-clock.md) and
[P1-03 random streams](doc/parity/parity-random.md) and
[P1-04 spatial contracts](doc/parity/parity-spatial-contracts.md).

[P3-16a capacity](doc/parity/parity-map-capacity.md) adds packed terrain/trees and interned definitions, coherent bounded snapshot chunks and viewport caches. The concrete parity target is 1500 × 1090 × 45 stored cells. Larger requests remain subject to measured work/memory/byte/deadline admission. Save 10 is the only supported save format; Saves 1–9 are retired without conversion under the current-format policy. Terrain content identities and source algorithms are unchanged.

[P3 integrated acceptance and P4 handoff](doc/parity/parity-p3-acceptance.md) covers
source terrain workflows and the separate seeded-world topology matrix. For
continuous editing, choose **Modify terrain → Terrain selection → Paint terrain**,
select **Raise terrain** or **Lower terrain**, and hold the left mouse button while
moving over the map. Holding still repeats quarter-level changes; Shift + left drag reverses
the action. Release or Escape stops further edits. Painting changes the shared
world immediately; source slope/occupancy/height limits still apply. Existing
coordinate preview/confirmation remains available. Current dense edit latency is
accepted by the owner; the earlier250 ms target is not claimed as met. Native,
deferred-browser and later full-game/import gates keep their recorded status.

Owner/Operator/Observer roles, independent reconnects, bounded queues and epoch
fencing remain in place. Prototype Save 1 is unsupported and cannot be converted.
See [the reference-world delivery](doc/parity/parity-reference-world.md).

P3 now has [source terrain semantics](doc/parity/parity-terrain-contract.md) and
[world-creation requests, stage seeds and measured admission budgets](doc/parity/parity-world-creation-contract.md).
[Canonical terrain state](doc/parity/parity-terrain-state.md) now includes ground,
quarter corners, water, decorations and zero-rail worlds. Owners can now use
**Game → New world** for flat empty worlds with name, stored H/V/Z dimensions,
global water, candidate preview and explicit replacement confirmation. [Terrain saves/transport](doc/parity/parity-terrain-transport.md)
and [rendering/picking](doc/parity/parity-terrain-rendering.md) are implemented;
[P3-06 empty-world creation](doc/parity/parity-empty-world.md) is implemented.
Empty H/V dimensions admit 1–2048, at most 1,700,000 stored cells, and Z1–64; Source defaults uses
30 × 42 × 6 stored cells and water1. [P3-07 heightmap creation](doc/parity/parity-heightmap.md)
adds opaque single-frame PNG/JPEG/BMP/GIF imports, image/terrain preview and reviewed
installed fixed maps. Heightmaps admit H/V1–2048 (at most 1,700,000 stored cells), Z1–64; image limits are
8 MiB, 4096 pixels per side and 4,194,304 total pixels. Imported terrain reopens
without its image. The [reviewed decoder](doc/parity/heightmap-decoder-review.md) is
pinned StbImageSharp 2.30.16 source under MIT, with bounded project-owned allocation
helpers and PNG preview encoding. Server/Docker notices retain its MIT grant;
SkiaSharp managed/native dependencies have been removed. FreeTrain's license is
unchanged. [P3-08 seeded relief](doc/parity/parity-seeded-relief.md) adds generated
plains/hills/mountains, seed and relief/scale/smoothness controls, detached preview
and exact confirmation. Generated admission is H/V16–2048 (at most 1,700,000 stored cells), Z8–64, water1…Z−4;
actual terrain and provenance reopen without regeneration. [P3-09 coasts](doc/parity/parity-coasts.md) adds islands,
independent world-compass coast directions, sea coverage targets (±5 percentage points),
actual surface-water metrics and bounded topology diagnostics, including full-size fixtures.
[P3-10 lakes and rivers](doc/parity/parity-water.md) adds gently irregular lake shores and smooth fractal river bends at the global water level, lake count/area and river direction/width/meander controls (None, North → South, East → West; matching coastal seas connect at the map boundary), EN/JA feedback and exact Save10 confirmation. Forests and starting areas are delivered in [P3-11](doc/parity/parity-forests.md): six species/18 ground treatments, source scatter, coverage/clustering/palette controls, connected level reservation and actual preview metrics. [P3-12 generation UX](doc/parity/parity-generation-ux.md) adds retained north-up/isometric previews, compass, measured presets and generation lifecycle feedback.
[P3-13 corner tools](doc/parity/parity-corner-terrain.md) add **Game → Modify terrain**:
Raise/Lower, source ground/corner picking, Ctrl reversal, Shift-drag or explicit
coordinate strokes, read-only legality/loss preview and one revalidated Confirm.
[Localized redraw](doc/parity/parity-terrain-rendering.md#localized-terrain-redraw--1-november-2026)
keeps validated snapshot identity and repaints changed terrain plus overlapping scenery.
[P3-14 rectangle tools](doc/parity/parity-rectangle-terrain.md) add normalized two-point
or coordinate rectangles, source Raise/Excavate profiles, explicit Repair,
Ctrl repair/Shift upper profile, per-site skips and one atomic confirmation.
Selections admit at most 64 inclusive cells; Repair includes the far edges while
Raise/Excavate operate on shared corners before those edges.
[P3-15 terraces and cliffs](doc/parity/parity-terraces.md) add separate Place/Remove terrace and Make/Restore cut actions, source voxel targeting, exact corner backups and explicit forest/ownership-loss previews. Changes preserve actual Save10 continuation. Full-size editing has [P3-17 acceptance](doc/parity/parity-p3-acceptance.md);
resource-heavy authoritative edits retain the documented 250 ms target miss.

## Current limits

These limits apply separately to each world:

| Resource | Limit |
| --- | --- |
| Map width and length (stored H/V dimensions) | Up to 2,048 cells each, with **width × length no greater than 1,700,000 cells** |
| Map height (Z) | Up to 64 levels |
| Objects | **65,536**: every building counts as one, and so does every voxel of covered ground, road and track. Forests, slopes and rivers do not count. City growth stops at 56,000 |
| Railway space | **65,536 occupied 3D cells (voxels)**, including tracks, piers, slope members and railway objects; larger footprints use multiple cells |
| Construction accounting history | **8,192 entries**, retained with the saved world |

For example, a 2,048 × 2,048 map exceeds the total-cell limit. Maps measuring
**1,500 × 1,090 × 45** have been tested with terrain and railway networks;
this is a tested size, rather than the maximum allowed dimensions. Very dense
worlds can reach resource or save-size limits sooner.

Edits exceeding a railway or accounting limit are blocked with an English or
Japanese explanation, without changing the world or charging money. Removing
railway objects frees railway space, but existing accounting entries are retained.
Saving and reopening does **not** reset either count. When the accounting history
is full, further changes needing a new entry require a new world; you can still
view, run and save the existing world.

See the [railway capacity report](doc/parity/parity-railway-capacity.md),
[moving-fleet measurements](doc/parity/parity-fleet-capacity.md) and
[station/passenger measurements](doc/parity/parity-station-capacity.md) for measured
performance, remaining latency issues and detailed limits. Station measurements
use explicitly controlled population supply; evolving city providers remain P7.

City buildings are available from the map's **City buildings** tool (`C`). Choose
one of 129 authored fixed, variable-height or half-voxel definitions from the
catalog, pick a map position or enter coordinates, review the server's footprint
and cost, then Confirm. Fixed/variable construction advances on source workdays during 09:00–17:59 with shared time. Inspect a site
for its actual stage progress; completed populated buildings supply nearby
stations. Use **Remove** or the inspector's removal button to review demolition.
English and Japanese controls, catalog text and source attribution are included.
Variable buildings offer supported heights; half buildings offer Back/Front and
cardinal direction choices. Cards retain source categories, authors and exact
definition IDs; their artwork, dimensions and price follow the current choice.
Search/filter state and per-definition choices survive browsing and peer updates.
Manual-only definitions remain selectable. Automatic growth remains a later P7 step.
See [P7-12 catalog workflows and verification](doc/parity/parity-city-catalog.md).

Use **Land ownership** (`O`) to buy or sell a rectangle. Pick two corners or enter
coordinates; the first corner must be on the ground and fixes the selection level.
Review eligible/skipped cells, reclamation and the exact debit or credit before
confirming. Selling pays current land value. Inspect a map location to see its
current value and property status; these reads do not change the world.
See [P7-15 land trading and verification](doc/parity/parity-land-trading.md).

## Parity source policy

The full-game parity target is stable **FreeTrain ExAV 2.1.1.12**, archive
[freetrain-exav-archive](https://github.com/oscarcs/freetrain-exav-archive).
The regression-only spatial reference uses source normal rail patterns. The connection screen
shows a separate synthetic 48×96 coastal terrain landscape, using canonical
quarter slopes, water, forests and terraces, plus a decorative coastal railway
loop and locally animated train. The lowest beach level is tree-free; the demo
has no creek. It never enters the game session or save path. Historical prototype assets retain prototype provenance. [P2-01 canonical preparation](doc/parity/parity-bundled-preparation.md)
now supplies pinned bundled inputs, converted surfaces and a prepared metadata
registry. [P2-02 executable recipes and gallery](doc/parity/parity-recipes.md)
and [P2-03 runtime plugin loading](doc/parity/parity-plugin-startup.md) are implemented;
[remaining acceptance and deferrals](doc/parity/parity-p2-acceptance.md) are tracked separately. P0-01 ExAV
discovery, P0-02 content and P0-03 workflow/scope reconciliation, P0-04/P0-05 source
specifications and [P0-06 scenario specification](doc/parity/parity-scenarios.md) are
complete. [P0-07 coverage and phase estimates](doc/parity/parity-report.md) are published;
[P0-08 optional V2 source review and launch/credits specification](doc/parity/parity-optional-plugins.md)
is complete. [P0-09 authority/scope integration](doc/parity/parity-exav-integration.md)
is complete at source level. [P0 coverage is closed](doc/parity/parity-phase-gates.md); P1 and runtime/native acceptance remain open. See
[the source inventory](doc/parity/parity-exav-inventory.md) and
[maintained source policy](doc/parity/feature-parity.md).

Keep LGPL bundled content separate from the non-LGPL V2 additional set, canonical
[https://github.com/FreeTrain-Online/additional-plugins-nonfree]. Startup support
uses explicit repeatable `--plugin-dir` arguments. Plugin list shows the
localized title of each enabled set from its `plugin-set.xml`.
See [the implemented loading/credits interface and source diagnostics](doc/parity/parity-plugin-startup.md).
The [P12-02 conversion record](doc/parity/parity-additional-plugin-set.md) tracks
the current AdditionalPluginSet recipes, source repairs and full-pack blockers.

## Prerequisites and checks

Install a .NET 10.0 SDK and Deno in `.deno-version` (2.9.8). See the official
[.NET download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and
[Deno installation guide](https://docs.deno.com/runtime/getting_started/installation/).

Frontend dependencies and tasks are defined in `web/deno.json`; `web/deno.lock`
pins transitive versions and integrity hashes. Python 3 (standard library only)
is also required to prepare/check the canonical bundled content.

The solution to build is `FreeTrain.Online.slnx`.

### C# language and .NET compatibility direction

The adopted baseline, assessed **15 November 2026**, is **C# 12.0 with
.NET 10 LTS**. Defer the Framework Mono port. Keep the runtime target `net10.0`;
any .NET 10.0 SDK builds the solution. .NET 10 is supported through
14 November 2028; .NET 8 and 9 reached end of support on 10 November 2026, so
neither is an appropriate older production baseline now. See the
[.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).

Use C# 12 as the source syntax ceiling: retain records, `with`, nullable
annotations, file-scoped namespaces, primary constructors and collection
expressions, and avoid introducing C# 13/14/15 or preview-only syntax. C# 12
is the lowest language revision that retains the constructs already used here
without a broad syntax rewrite. Moving to C# 10/11 would require removing
collection expressions and primary constructors without resolving the server's
runtime dependencies.

The compiler enforces `<LangVersion>12.0</LangVersion>` in the shared
`eng/Build.props`, covering source, tests and the probe projects that import it.
Do not use `latest`, `default` or `preview` for that setting, or override it in
individual projects. The existing CI solution build rejects syntax introduced
after C# 12; no separate linter is required. Older syntax remains permitted.
This language setting does not certify older-SDK or Mono execution. See Microsoft's
[language configuration](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version)
and [version mapping](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning).

Language, SDK and runtime compatibility are separate promises. An SDK 8 compiler
understands C# 12, but SDK 8 cannot build this `net10.0` solution. The current
server still requires ASP.NET Core, and code uses newer runtime/library APIs,
including `Convert.ToHexStringLower`, JSON constructor/nullability validation
options and WebSocket keepalive timeouts. Lowering `LangVersion` preserves an
older syntax baseline; it does not backport those APIs or certify Mono support.

`global.json` sets a minimum 10.0 SDK with `rollForward: latestFeature`, so
the newest installed 10.0 SDK at or above that minimum is used.
Prereleases stay disabled, and SDKs for other major versions are not accepted.
Locked restore, the complete solution, test runner, probe tools and publish
output are verified on the 1xx and 4xx feature bands. Keep installed SDKs on
current servicing patches. See
[SDK selection rules](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json).

For future Mono work, keep simulation rules independent of HTTP hosting and
centralize unavoidable platform compatibility helpers. Retain the existing
serializer's strict validation, canonical hashes and save/protocol behavior.
Reassess portable targets for individual libraries only with builds and tests
on the intended Mono version; Framework Mono's compiler and ASP.NET hosting
remain separate migration work even with a C# 12 syntax ceiling.

When updating an existing installation, use `FreeTrainOnline__…` for server
environment variables and `FREETRAIN_ONLINE_…` for deployment/frontend tooling.
The image is now `freetrain-online:prototype`. Reuse your existing save directory
or set `FREETRAIN_ONLINE_SAVE_VOLUME` to the existing Docker volume. Prototype
saves are rejected and preserved; the default world now writes canonical Save 10. Browser login and preference keys use `freetrain-online`;
sign in again and reselect language/color preferences after upgrading.

From the repository root:

```sh
./scripts/check-all.sh
```

This restores .NET packages in locked mode, builds
Release, runs headless tests, installs frontend packages with `deno install --frozen`, validates
shared fixtures, checks generated types and Svelte/TypeScript, and builds static
files into `web/dist/`.

A few checks compare the game with a stored hash or list. Each can be updated by hand:

| Check | What it prevents | When you change it on purpose |
| --- | --- | --- |
| [Pack check](doc/developer/deployment.md#pack-check) | A production server starting with damaged or unexpected plugin packs | `deploy.sh` sets it for each release |
| [`published-ids.txt`](tests/fixtures/published-ids.txt) | Removing or renaming a plugin ID that saved games use | Edit the list as its header explains |
| [`state-digests.txt`](tests/fixtures/state-digests.txt) | The simulation giving a different result by accident | Rerun the tests in update mode as its header explains |

The records in `doc/parity` are [frozen](doc/parity/README.md#frozen-records) and are not part
of this script.

For browser interaction checks after the build:

```sh
cd web
deno task install:browser
deno task test:browser
```

These tests build the Svelte shell into `web/dist/` and run Chromium against those
release static files. Two workers run by default; every worker owns its backend,
preview server, and temporary save directory. Each case starts a fresh backend,
also resetting credentials, access throttles, receipts and save slots. Canonical
cases restore a small real Save 10 fixture. The separate `startup` project exercises fresh
production world generation, while `prototype-regression` explicitly starts a
loopback-only `--prototype-regression-harness`. Routine screenshot captures have
been removed; functional canvas/pixel, focus, layout and EN/JA assertions remain.
These tests do not establish the final cross-platform browser matrix or native
IME behavior.

The unit task runs test files in parallel (`DENO_JOBS=4 deno task test` bounds
concurrency to four). Browser validation has the following commands:

Tests are organized by behavior; the [browser test guide](web/tests/browser/README.md)
maps functional suites and shows how to run an individual category.

The default, extended and continuation configurations generate all selected
fixture families through their C# scenarios before starting browser workers.
Playwright's own listing applies file, project, grep and shard filters to select
producers. Inputs and every companion oracle are validated in a unique temporary
run directory and removed afterward; files left in `tmp/` are never reused.
This requires the .NET SDK and restores locked test dependencies. Required tests
fail setup if a producer or output is missing, and the default reporter rejects
otherwise-green runs containing skipped tests. The same preflight runs in CI.
Capacity benchmarks require separately prepared inputs and their dedicated
`playwright.*capacity.config.ts` configurations, including station capacity.

| Task (from `web/`) | Scope |
| --- | --- |
| `deno task test:browser` | Build/check and default browser regressions, with representative content and language/direction lifecycles |
| `deno task test:browser:smoke` | Build/check and the `@smoke`-tagged CI subset: one representative case per critical workflow (startup, session, map, multiplayer, saves, clock, construction, trains) without generated fixtures |
| `deno task test:browser:run` | Same browser selection using an already-current build; accepts Playwright filters and `--workers` |
| `deno task test:browser:extended` | Build/check and comprehensive regressions, including all recipe variants, full EN/JA and direction lifecycles; excludes `@performance` |
| `deno task test:browser:performance` | Build/check and only the publication/large-world regressions, using one worker |
| `deno task test:browser:publication` | Opt-in incident-scale Release TLS and shaped WebSocket benchmark. [Setup and case selection](web/tests/browser-publication/README.md) |
| `deno task test:browser:continuation` | Build/check, generate the gameplay network with .NET tests, and require both mixed-network browser continuations |
| `deno task test:browser:station-continuation` | Build/check and all eight generated station continuation scenarios |
| `deno task test:browser:all` | Extended validation (including fleet/station continuation) followed by generated mixed-network continuation; builds the frontend once; excludes performance, optional-content and dedicated capacity suites |

Use `test:browser` for routine development, including ordinary UI and gameplay
changes. Its representative gallery exercises one recipe per handler/status
combination across all four seasons and both lighting modes. The default suite
also retains the 54-variant stationary-object gallery on the live world canvas:
it checks source pixel samples, save/reload, removal behavior, keyboard controls,
narrow layout and observer restrictions. This is ongoing integration coverage,
even after the initial asset review.

Use `test:browser:extended` after changes to asset inputs, content generation,
recipe bindings or shared rendering, or when validating the full language
and direction matrices. It includes the default tests and the
exhaustive gallery sweep of every bundled recipe in every season/light variant.
Use `test:browser:continuation` for generated mixed-network save/gameplay
continuation coverage, especially after shared construction/transport changes.
Use `test:browser:all` for comprehensive/release validation or when both extended
and continuation coverage apply. The exhaustive gallery currently runs as part
of both `extended` and `all`; there is no separate asset-validation task.

Every spec has one explicit owner in `web/tests/browser/spec-ownership.ts`.
Discovery fails on unowned, missing or multiply assigned files. Default and
extended share the canonical, prototype-regression and startup owners; mixed
continuation, optional content and capacity use their dedicated configurations.
`@extended` matrices belong to extended; `@performance` cases belong exclusively
to the sequential performance task. Optional/capacity commands remain opt-in.

PR/push CI runs only `test:browser:smoke`, selected by the `@smoke` tag through
`playwright.smoke.config.ts`. Smoke cases must stay fast, reliable and free of
C#-generated fixtures; tag a new case only when it is the sole witness of a
critical workflow. The default, extended, continuation and performance tasks are
not run in CI; run them locally before merging changes in their areas and for
release validation. CI uses the same frozen dependencies and tasks as local runs.

Each invocation gets a fresh `tmp/browser-run-*` artifact directory. Set
`FREETRAIN_BROWSER_ARTIFACT_ROOT` to a unique absolute path to choose it. It holds
`report.json` (case attempts, durations, skips, retries and test-step timings),
`timings/setup.json` (discovery, harness, build/fixture generation and validation),
`timings/worker-*.json` (backend/preview startup), `test-results/` (failure traces)
and `evidence/` (custom measurements/screenshots). The legacy
`FREETRAIN_ONLINE_BROWSER_EVIDENCE` override still works; keep it inside the
artifact root when collecting one artifact. CI uploads the entire root on
success or failure. Required selections fail on skips or retry-dependent success.
Use a different root for each repeat or each task in `test:browser:all` to retain
all reports; leave the variable unset for automatic unique roots locally.

For stability measurements, run the same explicit file/grep selection three
times with fresh roots, without retries. Compare equivalent selections and report
build, setup and browser time separately. A filtered run does not establish the
complete suite runtime or satisfy the three-full-local/three-Linux-run gate in
`tmp/web-browser-test-audit.md`; collect those results separately when requested.

Gallery sweeps check browser image decoding, recipe rendering, frame/diagnostic
counts and errors, with focused pixel assertions for effects. They do not compare
every object's appearance against an approved reference image or establish full
visual fidelity. Asset hashes and recipe/mask structure are also checked by the
unit tests; human visual acceptance remains separate.

Continuation tasks use the same locked C# fixture preflight as the default run;
no pre-existing test build or manually exported fixture variables are required.
Optional-content and dedicated capacity configurations retain their own commands.

## Local development

In separate terminals:

```sh
dotnet run --project src/FreeTrain.Online.Server --no-launch-profile
```

```sh
deno task --cwd web dev
```

Open the Vite loopback URL printed in the second terminal. The server binds to
`http://127.0.0.1:5080`; Vite proxies `/api` HTTP and WebSocket traffic to it.
`GET /health` reports service health and automatic-checkpoint errors. The live map
uses source H/V terrain geometry. Each participant has
one active socket; tabs sharing cookies share that identity. Local browsers
receive independent Owner identities. Train/construction operations are
unavailable until their canonical implementations arrive.

Under the Vite dev server the construction dialogs also show typed X/Y
coordinate fields, Pick start/end buttons and a Preview (or Check) button,
developer aids that players do not see: for them a map pick previews by itself. To show them in a
production build (as the browser tests do), set the flag in the browser console
and reload:

```js
localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true}')
```

Fresh-world defaults can be configured with `FreeTrainOnline__StartupWorld__…`:
`Width` (H: 400), `Height` (V: 600), `Hills` (35, range 0–100), `TreesPercent` (15, range
0–90), and `Water` (`Random`, `Dry`, `Lake`, `River`, or `Coast`). Set `Seed` to an
integer for reproducible terrain; omit it for a fresh random seed. A few seeds have no
valid map: a random one is replaced, a configured one stops startup. These settings
only apply when there is no usable checkpoint. The chosen seed and generation
parameters are retained in Save 10 along with the actual map. The old rail-loop
map remains an explicit regression fixture; it is no longer a startup world.

### Developer scenarios

For hands-on testing, the server can build a small, medium or large developer city
([`DevCityScene`](src/FreeTrain.Online.Scenarios/DevCityScene.cs)), completed
through the real construction lifecycle. It is built by
[`DevScenarios`](src/FreeTrain.Online.Scenarios/DevScenarios.cs), so it always
matches the current save format.

- **Railway** ([`DevRailNetwork`](src/FreeTrain.Online.Scenarios/DevRailNetwork.cs)),
  laid out after the ExAV sample world データ０１: a double-track main line
  that zigzags across the map with a station at every jog, and branch loops that
  leave and rejoin it at junctions, each with a terminal station. Small has 4
  main-line stations and 2 branches, medium 6 and 3. Large (256 × 256) has 10
  and 5 taller branches, each also with a stop on both legs: 25 stations and 32
  trains. Every track is one-way, so
  trains never meet head-on. Main-line trains use the Simple controller. Each
  branch line has a timetable controller whose one junction setting sends its
  trains into the branch. Platforms are as long as the trains (4 cars small, 8
  medium and large), so every train stops at every platform on its line.
  Station buildings come from the whole station catalog in a seeded order, one
  kind per station. A large building is used only where it keeps a cell clear of
  the track and other stations and is within reach of its own platforms alone;
  otherwise the next kind is tried.
- **City:** the budgets of the [capacity cities](doc/parity/parity-city-capacity.md)
  (200 or 2,000 structures, roads and land), placed Monday to Wednesday. Large
  has 4,000 structures, half medium's density: the capacity scenes' 10,000 do
  not fit the city save format. The
  buildings are a weighted mix of the buildings the computer may build: mostly
  homes, then offices and shops, then every other kind. Each building family
  (one name, any size or colour) appears in turn. A kind with only a few families
  takes proportionally fewer turns, and landmarks of 12 or more cells appear once
  per 1,000 structures. Only buildings of up to four floors are used, so every
  site completes by Friday 23:00. Sites nearest a station are taken first, so
  the city grows along the line.
- **Countryside:** before the buildings, the lower half of the map gets farming
  hot spots (one per 1,024 cells): clusters of small fields of farmland, rice,
  greenhouses, mixed land or forest, with a path between fields. Every covered
  cell counts towards the scene's 8,192 owners, so large has smaller hot
  spots. With optional content such as
  AdditionalPluginSet, its player-only parts (sloped roads, piers, breakwaters)
  are never placed.

| Build | small | medium | large |
| --- | --- | --- | --- |
| Complete (construction finished, Friday 23:00) | about 15 s | about 3 min | about 7½ min |
| Unfinished (`complete=false`: buildings still under construction, Monday 09:00) | about 4 s | about 1 min | about 3 min |
| From the cache | under 1 s | under 1 s | under 1 s |

With AdditionalPluginSet enabled, medium takes about 4 minutes complete and
1½ minutes unfinished, large about 12 minutes complete and 4½ unfinished.

Built saves are cached in `FreeTrainOnline__DevScenarios__CacheDirectory`
(default `freetrain-dev-scenarios` in the system temporary directory; `none`
turns the cache off). A cache entry is used only while the save format, the
bundled catalog and the compiled simulation, content, persistence and scenario
code are unchanged, so a change to the rules always triggers a fresh build.
The newest 8 entries are kept.

- **At startup:** set `FreeTrainOnline__StartupWorld__Scenario=small` (or
  `medium`). As with the other startup settings, it only applies when there is no
  usable checkpoint, so start with an empty saves directory. `Seed` then seeds
  the city, and `ScenarioComplete=false` starts it unfinished.
- **While running:** start the server with
  `FreeTrainOnline__DevScenarios__Enabled=true`. An Owner can then replace the
  current world. `expectedWorldEpoch` is the `worldEpoch` that `/api/bootstrap`
  reports:

  ```sh
  curl -c cookies -H 'Content-Type: application/json' -d '{"secret":""}' http://127.0.0.1:5080/api/access
  curl -b cookies -X POST 'http://127.0.0.1:5080/api/dev/scenarios/build?size=medium&complete=false&expectedWorldEpoch=1'
  curl -b cookies 'http://127.0.0.1:5080/api/dev/scenarios'       # sizes and job: state, progress 0–1, cached
  curl -b cookies -X POST 'http://127.0.0.1:5080/api/dev/scenarios/cancel'
  ```

  In the browser, **Game ▸ New world** then shows a **Developer test city**
  section with the size, seed and "Finish construction before loading", a
  progress bar and Cancel. Without the setting, the section isn't shown.

  For mixed-world frame pacing, clear **Finish construction before loading**,
  choose **Build test city**, confirm the replacement, then press **Run**.
  At seed 3, small starts with 8 trains and 164 active sites among 200 structures.
  Medium starts with 12 trains and 1,315 active sites among 2,000 structures.
  Large starts with 32 trains and 2,125 active sites among 4,000 structures.
  These are fixed presets. Turn on **View → Show frame rate (debug)** to compare
  mean draw time and the longest animation-frame gap in each half-second window.
  The [Chrome profiler](#mixed-world-frame-pacing) runs the same cities in isolation.

  The build runs in the background. When it finishes, the city loads like an
  uploaded save, and every connected player receives it. The endpoints don't
  exist unless the setting is on, and it is off by default.

For a remote binding, configure `FreeTrainOnline__OperatorSecret` on the server. The
browser exchanges the access key for an HttpOnly, SameSite cookie. Keep the static
client and service behind one HTTPS origin. The release container serves both;
Caddy provides HTTPS/WSS. Additional remote participants use separate `FreeTrainOnline__Participants__0__Id`,
`__Role` (`owner`, `operator`, `observer`) and `__Secret` settings.
Save/load mutations require an owner. **Leave game** revokes this login and returns
to sign-in, allowing you to connect with another participant key.
For a complete local setup with Owner, Operator and Observer clients, see
[multiplayer operation guide](doc/developer/multiplayer-operation.md).
No secret belongs in frontend configuration. Optional explicit
origins use `FreeTrainOnline__AllowedOrigins__0`; lifecycle and queue settings use
`FreeTrainOnline__Network__<Property>`. See
[NetworkOptions](src/FreeTrain.Online.Server/NetworkSession.cs) for defaults and limits.

Save 15 checkpoints run every 30 seconds by default and at clean shutdown. A valid
checkpoint restores the paused world with a fresh server incarnation. If startup
rejects a checkpoint, the server reports the error, discards the checkpoint and
starts a fresh world. A checkpoint that may be good but cannot be used, such as one that
needs a missing pack, [is kept and stops startup](doc/developer/deployment.md#checkpoint-kept-at-startup)
instead. Named slots and automatic checkpointing remain available.
Uncertain command outcomes are never replayed across connections.
`web/dist/` contains the Svelte static artifact; production needs no frontend process.

If using the workspace-local SDK installed during the first implementation,
prepend `$PWD/.tools/dotnet` to `PATH`. `.tools/` is ignored and not required by
the source. In a restricted execution environment, set `DOTNET_CLI_HOME` to a
writable temporary directory; .NET build/test and local web servers also need
permission to create local sockets.

## Playing the map

The map fills the viewport. Click a rail to inspect its source normal-pattern
index and stable location; drag to pan and use the wheel or zoom buttons.
Middle drag or Space + drag pans in every tool. **Check a location** offers level
selection and Free / Four directions / Eight directions alignment with an optional
anchor. The server verifies H/V bounds and projection without changing the world.
Construction confirmation and removal are disabled. Run/Pause/Step advance only
the source-minute calendar; gameplay consumers remain future slices.

Game panels preserve canvas/camera identity. **View** offers height cut and local
appearance controls. **Settings** offers English/Japanese and four persisted color
schemes. Narrow panels support Expand / Reduce and internal scrolling. Toolbars
support Tab, arrows, Home and End. Before joining or after disconnect, the session
dialog appears over a separate inert demo map. A failed Leave offers Retry leave.

Save/upload replacement requires Owner access and explicit confirmation. File
validation rejects unsupported inputs before a replacement modal is shown.
The explicit historical regression harness retains station/controller/construction
UI tests; those results do not establish canonical gameplay behavior.

Prepare/check bundled content:

```sh
deno task --cwd web import:content
deno task --cwd web check:content
```

These tasks invoke the .NET plugin CLI (`FreeTrain.Online.Plugins.Cli`) against
`plugins/` and [core content inputs](content/README.md), validating manifests
and compiling the prepared catalog, day/night PNG sheets, and notices into
`.cache/prepared-content/`. Generated media preserve
`plugins/<original-plugin-id>/` and distribute per-image provenance and plugin
metadata. Open `/content-gallery.html` for read-only recipe/variant inspection. The page is in
English and lists each contribution's names in every language its plugin has.
See [plugin authoring](doc/plugin-authoring.md) and
[P2-02 attribution, rendering and acceptance limits](doc/parity/parity-recipes.md).

Default builds and Docker need no Python, archive checkout, original
[FreeTrain SE](https://github.com/rdmark/FreeTrainSE) source, or optional repository.

The regression-only synthetic rail world retains its distinct pack and Save 10 identity.
Historical demo/regression PNGs, variants, masks and notices in `web/public/prototype/`
remain frozen artifacts; they no longer trigger historical source import during normal builds. Browser decode
stays outside the paint loop. Build checks reject generated drift and stale files.

## Saves and sound

**Game → Settings** contains language and gesture-enabled sound.
**Session** (also in Game on narrow screens) contains reconnect and Leave game.
**About FreeTrain Online**, available in the Game menu and the connect dialog,
shows the copyright lines and the LGPL notice. Its **Credits** button rolls the
names of the original author and contributors, the English version's and this
project's over the original FreeTrain splash screen; its **License** button
displays the full LGPL 2.1 text and the third-party notices.

**Save 15 is the current canonical format.** The Open and save panel also imports
binary and SOAP saves of the original FreeTrain, FreeTrain Ex and supported ExAV versions. It previews what can be kept and shows an
import report after replacement. Loading or importing a map stops the game for everyone until it is done;
if it fails or is cancelled, the game continues. Uploads,
downloads, snapshots and checkpoints have a 256 MiB limit. An upload can be a zip archive with one save in
it; a legacy save in one can be up to 512 MiB unpacked, a limit the server can change.
See the [transfer and storage limits](doc/developer/deployment.md#transfer-and-storage-limits).

Save slot and Download save capture the validated H/V rail graph, stable entities/footprints and allocator, source-minute clock, paused state and all versioned random streams. Load/upload validates dimensions,
unique occupied cells, source patterns and ruleset/content/pack compatibility.
When the catalog changes, a current-format save can be rebound if every
referenced contribution resolves by ID and the rebound world passes validation.
The synthetic reference profile additionally requires reciprocal loop connectivity
and all eight headings; mixed railway state allows open and disconnected networks.
All profile checks complete before replacing the world and advancing
the epoch. Uploading an earlier FreeTrain Online format (Saves 1–15) returns
`incompatibleSave` and preserves the current world.

`FreeTrainOnline__Saves__Directory` selects the save directory.
`/api/saves/status` reports availability and startup errors.
See the [Save 16 contract](protocol/save-v16.schema.json),
[recovery procedure](doc/developer/deployment.md#restore-and-rollback) and
[save compatibility and plugin authoring guide](doc/developer/save-content-compatibility.md).

**Settings → Music & sound effects → Play sound effects** (on by default, kept per browser, with its own
volume) plays committed canonical train departures and the construction, train and purchase
effects; sound starts at your first click or key press. The world's **Default departure
bell**, in the same panel, is shared by all players and set by the Owner. Local switch,
browser gesture, visibility and viewport rules apply. Reconnects and refreshes do not replay
events.

## Release deployment and profiling

```sh
./scripts/build-web-release.sh
PLAYWRIGHT_BROWSERS_PATH=/tmp/freetrain-online-playwright deno task --cwd web test:deployment
```

Release image/static archives and checksums go into `tmp/release/`. Deployment
checks use a disposable Compose project, Linux x64 runtime, one HTTPS/WSS origin,
and persistent test volumes. The [runbook](doc/developer/deployment.md)
covers configuration, local certificates, controlled public hosting, health,
updates, shutdown and independent backup restoration. Its final section covers
[deployment on Google Cloud](doc/developer/deployment.md#google-cloud-deployment).

Browser workers choose available loopback ports automatically. To select port
ranges, set `FREETRAIN_ONLINE_TEST_SERVER_PORT=5182 FREETRAIN_ONLINE_TEST_WEB_PORT=4182`.
Each parallel slot reserves a stride of four from those bases; canonical/startup
servers add one to that slot's base. Reserve both ranges when overriding ports.
Only servers required by the selected tests are started. `FREETRAIN_ONLINE_API_TARGET` changes the Vite
development/preview proxy target only; the production client uses its own origin.
Browser tests use Release server builds by default. To check development-build
latency and connection behavior, build the server with `-c Debug` and set
`FREETRAIN_ONLINE_TEST_SERVER_CONFIGURATION=Debug` for the browser run.

### Mixed-world frame pacing

Build once from the repository root, then run either [developer city](#developer-scenarios)
with installed Chrome. Rebuild after changing the server or web client.

```sh
dotnet build src/FreeTrain.Online.Server -c Release
deno task --cwd web build
CHANNEL=chrome deno task --cwd web profile:zoom
CHANNEL=chrome SCENARIO=medium CPU_PROFILE=1 deno task --cwd web profile:zoom
```

[`profile-zoom.ts`](web/scripts/profile-zoom.ts) starts a loopback server with
temporary saves, seed 3 and unfinished construction. It warms up for 3 seconds
at each zoom and samples 8 seconds at 150% by default (1600×1000, DPR 2).
Check the logged renderer and 2D canvas status for software fallback.
Use `COMPLETE=true` for the finished city, `SAMPLE_MS` for duration, `DPR` for
pixel ratio or `ZOOMS=3,2,1.5,1.25` for a sweep. The clock keeps running
between zooms, so run one zoom per invocation to compare the same starting city.

Each run writes JSON under `tmp/profile-zoom/` with the meter text, individual
paints, animation frames and applied revisions. `intoRevisionMs` measures gaps
ending on the first frame observing a changed revision, `afterRevisionMs` the
next gap and `otherGapMs` the remaining gaps. Multiple updates can arrive
between frames, so these intervals describe what the client saw. Set
`CPU_PROFILE=1` for a separate four-second DevTools CPU capture after each sample.

## Headless scenario

Run the historical prototype 10,000-tick scenario without starting an HTTP listener:

```sh
dotnet run --project src/FreeTrain.Online.Server -c Release --no-build --no-restore -- --headless-trace 10000
```

Append an output path to write full per-tick state/event NDJSON. The command
prints counts and a SHA-256. The .NET test suite compares two complete
10,000-tick traces and checks movement legality,
station timing, manual control, accounting atomicity and host isolation. These
are historical regression checks, not canonical gameplay/capacity evidence.

## Contract changes

The spatial integration now uses **protocol 7**, with explicit ruleset/content/pack
identity, coordinate-system tags and per-car eight-direction heading indices.
Restart/deploy matching artifacts together; protocol 2/3 peers receive HTTP 426.
The default profile is `reference-spatial-4` / `reference-spatial-content-2`,
with H/V bounds, `normal0`..`normal11` track patterns and canonical Save 10. Unknown
profiles/packs block reveal. See [P1-01c](doc/parity/parity-reference-world.md) and [terrain save/transport scope](doc/parity/parity-terrain-transport.md).

Edit `protocol/schema.json`, run
`deno task --cwd web generate:contracts`, and update the C# DTOs and shared
fixtures together. See [the protocol notes](protocol/README.md). Keep protocol, content,
and save versions independent.

To change frontend dependency versions, edit `web/deno.json`, then run:

```sh
deno install --config web/deno.json --frozen=false
```

Commit the updated `web/deno.lock` together with the dependency changes. Ordinary
installs and tasks use the frozen lockfile and fail if it is out of date.

### Optional plugin directories

The executable accepts repeatable `--plugin-dir /path/to/plugin-set` arguments.
Each directory contains `plugin-set.xml` source metadata or a prepared
`prepared-pack.json` distribution. Optional content, credits, notices and cache
remain with the separate plugin distribution; normal builds require none of it.
See [runtime configuration, external preparation and current full-suite limits](doc/parity/parity-plugin-startup.md).
