# How the port was made

This is the record that was kept while FreeTrain Online was written, from October to
December 2026. The newest work comes first. It was the top part of `README.web.md`,
which has been retired.

**This is history, not documentation.** Each entry describes the game on the day it was
written, so later entries change what earlier ones say. In particular, save and protocol
numbers, limits, labels and "remaining work" are those of that day.

For the game as it is now, see:

- [Getting started](../getting-started.md) and the
  [player manual](https://freetrain-online.github.io/freetrain/)
- [Development guide](../developer/development.md)
- [Wire protocol and save format](../../protocol/README.md)

The evidence behind each step is in this directory, and the [index](README.md) lists the main
records. P10 (opening old saves) and P11 (hosting) have no entries here: see the
[P10](parity-p10-acceptance.md) and [P11](parity-p11-acceptance.md) acceptance records.
P0 to P11 are the phases of the port. EN and JA are English and Japanese, and ExAV is
FreeTrain EX A-version, the game that was ported.

## After the port: 21–31 December

**World information — 31 December:** **Game → World information** shows the world's name, author and description, and the Owner can change them. Below them it shows the map's size and the numbers of trains, stations and other objects. The texts are saved with the world and shown in the slot details. **New world** fills in the name you signed in with as the author; an anonymous local player has none. A world without a name is now **Nameless** (**ななしさん**, ExAV's default, in Japanese). Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Protocol notes](../../protocol/README.md#world-information-additive).

**Signals that hold a train — 30 December:** Two more kinds of signal hold trains whatever their diagram. A **block signal** reserves the
track up to the next one before it lets a train go, and trains that wait for the same track go in the order
they came. It continues nanashi's BlockSystem plugin from ExAV 2.0.2.1, where the player marked the blocks.
A **pass-monitor signal** (nanashi's plugin from the same release) holds a train until a car stands on a linked **monitoring point**; choose *Link monitoring points*
in the Signals task to link them. While the task is open, or one of them is selected, the map shows the links and
the reserved track.

**Trains leave at the map's edge — 27 December:** [Map edge](parity-fleet-movement.md#map-edge). Trains now leave the map only at its actual edge. ExAV also sent them outside in the top and bottom rows that its own window hides, so on small maps trains vanished from track you could see. The rule is the same for imported ExAV worlds. Where a track ended at ExAV's edge, the import report's summary lists it; extend the track to the actual edge to send trains off the map again. Trains that are outside in an existing save come back as usual.

**Trains glide over the map's edge — 27 December:** [Leaving the map](../developer/smooth-train-feasibility.md#leaving-the-map--27-december-2026). A train now slides off the map car by car, and back onto it, instead of jumping voxel by voxel until it is gone. Movement times, fares and saves are unchanged. Save 16 and Protocol 20 keep their numbers; deploy the server and web build together, or trains keep jumping at the edge.

**WebGL2 map — 26 December:** [Map rendering](../developer/web-map-rendering.md). The live map now draws with WebGL2, which keeps panning and running trains smooth in Safari and Firefox. Without WebGL2 or a GPU it falls back to Canvas 2D by itself, and `/?renderer=canvas2d` asks for Canvas 2D.

**Hard bankruptcy — 26 December:** **Game → Settings → Options → Bankruptcy** has a new check box, **Continue game after bankruptcy**. It is on by default, which is ExAV's behavior. When the Owner clears it, the game ends as soon as funds reach zero: the clock stops and every player sees **Game Over**, with **Load game** and **New world** (Owner only) and **Leave game**. The rule belongs to the world and is saved with it. Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Hard bankruptcy](parity-economy-bankruptcy.md#hard-bankruptcy-26-december-2026).

**Menu labels — 25 December:** [Menus](parity-workflow-menus.md). Menu items now use ExAV's own names, such as **線路工事** (Lay track), **駅工事** (Build station), **建物総合** (Buildings), **ダイヤ設定** (Diagram settings), **銀行** (Bank) and **証券会社** (Stock market); English follows FreeTrain SE. The tool strip, task cards and most panel headings keep their names. **Save image of entire map** moved from Help to the top of the Game menu, and View follows ExAV's order. Web only.

**Default departure bell — 25 December:** **Settings → Music & sound effects → Default departure bell** now belongs to the world. It rings at every platform without a bell of its own, and only the Owner can change it; it replaces the local bell preview that was there. A platform follows the default until you choose a bell for it in its properties, where the standard bell can also be chosen explicitly. ExAV has only the per-platform choice. Save 16 and Protocol 20 keep their numbers (the new fields are optional), but deploy the server and web build together. [Departure bells](parity-departure-bells.md#the-worlds-default-bell).

**Compact live updates — 23 December:** Running trains, car positions, the scheduled queue and share prices are now sent to browsers as small changes instead of complete rows. On a long-played 1500×1090 map with 96 running cars, an average update fell from 180 KB to 13.5 KB. Departure bells wait for the next regular update, up to 0.2 seconds. This is **Protocol 20** (see the [protocol notes](../../protocol/README.md#protocol-20-compact-train-traffic)): deploy the server and web build together; older clients get HTTP 426. Save 16 is unchanged.

**Compact city heat — 21 December:** Saves now store the city's land-value heat compactly. Its three grids were the bulk of a large map's save and grew to tens of MiB as heat spread, until a long game on a 1500×1090 map could no longer be saved. They are now a few MiB at most, saved exactly, and counted separately from the 16 MiB limit on the rest of the world. This is **Save 16** (see the [protocol notes](../../protocol/README.md#save-16-compact-city-heat)): Save 15 files are refused, and Protocol 19 is unchanged. A failed automatic checkpoint no longer stops the server; players see it in the news ticker.

## P9: menus, options, sound and help

**P9 integrated acceptance — 16 December:** [Workflow acceptance](parity-p9-acceptance.md) closes P9 for the bundled game in the browser. Every menu, toolbar and dialog action from ExAV now leads to a working panel, tool or dialog, or has a recorded reason why not. The English and Japanese player manual matches the game. A new automated check confirms that every control in every panel has an accessible name; it found one small fix in the building catalog. The save, import and recovery chapters of the manual are finished in P10. Protocol 19 and Save 15 are unchanged.

**Parked cars — 16 December:** [Road accessories and cars](parity-road-extensions.md#stretch-road-cars-delivery). **Road → Cars** (自動車, shortcut P) places decorative parked cars, trucks and buses on roads, free, from a new bundled original set: seven vehicles, each facing either way in either lane, in eight colours. Choose a type in the catalog and a colour, then point at a road. Remove takes only cars; removing a road removes its cars; track or road that would make a level crossing under a car is refused. Cars never move. This is **Protocol 19 and Save 15**: older clients get HTTP 426, Save 14 files are refused, and the bundled catalog hash changed.

**Music & sound — 15 December:** [Audio policy](../web-audio-policy.md). **Game → Settings → Music & sound** (音楽・効果音) now holds every audio setting in one panel. **Music** is None, **Ambient** or **Choose track**. Ambient repeats a random piece for 2, 3 or 4 minutes, finishes the current pass, then rests before choosing another. Choose track loops the track picked in a drop-down and shows its composer. A music volume slider follows. **Sound effects** has the on/off switch that used to be in the Game menu, a new volume slider for the effects and departure bells, and the departure bell preview that used to be in Settings. Everything is kept per browser.

**P9-HELP player manual — 13 December:** [Manual site delivery](parity-manual-site.md). The English/Japanese player manual is a small, phone-friendly site built separately from the game. **Game → Help** opens it in a dialog; a new-tab link opens the current chapter directly. The [manual README](../../web/manual/README.md) lists its components, build command and GitHub Pages setup. The first edition uses general task instructions and one schematic, with no UI screenshots. P10 historical import and recovery instructions remain to be added when those workflows are delivered.

**Menu tidy-up — 9 December:** [Menus](parity-workflow-menus.md). Menu items that led to the same place are now one item. **Railway → Stations** includes the footbridge, and **Speed limits** includes its three sections. **Construction → Road construction** includes road accessories and cars. **City buildings** includes half-voxel buildings and the soccer stadium. **Modify terrain** includes rectangles and terraces, and **Land and ground cover** includes ground cover and land trading. Choose the mode inside the task, as before. **View → Train information** (also ExAV's Train tracking) opens its own panel, where you pick a train, see its details, and move to or follow it; the View panel no longer has a train section. Show electric poles and Height cut are in **Game → Settings → View**, and Test train colors is in **Settings**. View → Map is gone because there is only one map view; Ctrl+M still focuses the map. Protocol and saves are unchanged.

**P9-15 English/Japanese localization — 9 December:** [Localization closure](parity-workflow-localization.md). Game terms now read the same in every panel, from a checked EN/JA glossary. Four English labels changed: the funds readout says **Funds** (not Cash), the third speed-limit level is **High** (Low / Medium / High; the clock's Fast is unchanged), and the Trains pages are **Buy trains** and **Owned trains**, as their Railway menu items. The bank counter's term choices (1 yr 5% …) no longer break one letter per line on narrow screens. Every panel, task card and dialog was checked in English and Japanese at desktop and phone widths.

**P9-14 settings and options — 8 December:** [Settings and options closure](parity-workflow-settings.md). Every option in ExAV's options dialog now has a home. **Game → Settings → Settings** holds the game message display and the bankruptcy rescue amount. **Game → Settings → View** holds electric poles, trees and drawing ranges, then **Station names** and **Train names**, each with a font, a size in points (8–16, as ExAV's font dialog) and a colour, and a black sample. The defaults are ExAV's: station names on at 10 pt in white, train names off at 8 pt in yellow, poles on. Every choice applies at once and is kept in this browser for every role, including **Show electric poles**, which used to reset on each load. If the browser refuses to store a choice, it still applies until the page is reloaded and the panel says so.

**P9-13 content diagnostics and About — 8 December:** [Content diagnostics, About and support](parity-workflow-diagnostics.md). **Game → Installed plugins** (プラグイン一覧) lists the content the server runs: the bundled set and any optional sets, with their versions, catalog hashes and notices, then every plugin with its name, author, version, contact, content set and dependencies. Choose a column heading to sort, and again to reverse. **Game → Help → About FreeTrain Online** shows the build, protocol, save format and content identity, the FreeTrain, FreeTrainEx and FreeTrainEx-Av copyright lines and the LGPL notice. Its **Credits** and **License** buttons replace the separate Help menu items, and the connect dialog's About button replaces its Credits and License buttons. When the server rejects an uploaded save, **Save and restore** now says what the save needs: its format, its world rules and each required content pack, marked installed or not. Nothing is replaced.

**P9-12 inspectors — 8 December:** [Remaining inspectors](parity-workflow-inspectors.md). With **Inspect** chosen, right-click a station to open its information; right-clicking anything else does nothing, as in ExAV. **View → Land value inspection** (地価の検査) shows the land value of the ground under the pointer; on a phone, tap the map. **Construction → Road → Accessories** and **Cars** open Road construction on its (empty) accessories and cars list. The English inspector's "Owner" label no longer breaks inside the word.

**P9-11 category tree — 8 December:** [Category tree](parity-workflow-categories.md). The Building catalog's **Category** field is now a tree, like ExAV's 建物類別一覧 window. It holds Railway, Road and Construction, their categories, and below **City buildings** and **Ground cover** their source groups, such as *Half-voxel buildings › Old houses*. Each node shows how many cards it has. Use the arrow keys or tap to move through it. **Show all** (全表示) off hides nodes the search leaves empty. A ● marks where your current choice is. **View → Building catalog** opens the catalog with the tree ready. On a phone, choosing a node closes the tree so its cards show.

**Tool strip icons and train buttons — 8 December:** the left tool strip uses ExAV's own toolbar icons, redrawn as sharp vector art, plus new icons for Inspect (a pointing hand), Road and Land (a spruce). The single Trains button is now ExAV's three train buttons, **Train placement**, **Train trading** and **Diagram settings**. Each opens the Trains panel on its own page (Owned trains, Buy trains, Controller manager), and pressing it again closes the panel. Click the **game time** in the command bar for ExAV's three day/night buttons (Follow clock, Always day, Always night); they share their setting with the View panel's Day and night choice. See [P9-03-A12/A13](parity-workflow-menus.md) and [P9-05-A07](parity-workflow-appearance.md).

**Tool strip — 8 December:** the left tool strip now follows ExAV's toolbar and has 12 buttons instead of 19. **Special rails** replaces the Bridge, Girder viaduct, Tunnel and Train garage buttons and opens the kind you last chose in the Building catalog (Bridge at first). **City buildings** also covers the soccer stadium. Signals, electric poles and speed limits no longer have buttons. Every one of these still opens from its Railway or Construction menu item, its catalog cards and its letter (B, V, U, H, K, F, E, L). See [P9-03-A11](parity-workflow-menus.md).

**P9-10 catalog completion — 8 December:** [Catalog completion](parity-workflow-catalog.md). Every construction choice now comes from the **Building catalog**: platforms (with their direction), passage materials, speed limits, electric poles, the four special rails, road styles (with their preview patterns), ground cover, fences and the special structures join stations, signals, accessories and city buildings. A task shows its current choice and **Choose from catalog** opens the right category; picking a card opens its task. Half-voxel buildings choose their side on the card, and **Random design** picks a random design of a card after each placement. The Trains panel keeps the train you were browsing, its length, search and filters when it closes. Protocol and saves are unchanged.

**P9-09 sound effects — 8 December:** [Sound effects](parity-workflow-sound.md). The game plays ExAV's three effect sounds: construction sites as they rise, trains as they move, and a purchase sound when you buy, place or withdraw a train. Construction and trains are heard where you can see them on your map, whoever built or runs them; the purchase sound is only for your own trains. **Settings → Sound effects** (also the on/off switch at Game → Settings → Sound effects) turns them and the departure bells on or off; it is on by default, kept per browser, and replaces the old *Enable sound* button. Browsers only allow sound after you click or press a key, so sound starts then. Protocol and saves are unchanged.

**P9-08 messages and news ticker — 8 December:** [Messages and error presentation](parity-workflow-messages.md). Settings has ExAV's **Error message display**: show errors in the status line for 1–10 seconds (3 by default), or as message boxes that stay until you press OK. Errors make no sound; an error icon and a screen-reader announcement mark them. A **news ticker** to the left of the zoom buttons shows the latest message with its game time; click it to scroll through earlier ones. It collects rejections, connection problems, clock halts and the bank, rescue and market notices, and **Show news ticker** in Settings hides it (on by default; kept per browser). If the game itself hits an unexpected error, a message with **Details…** opens a copyable error report for bug reports. Protocol and saves are unchanged.

**P9-07 train tracking and minimap — 7 December:** [Train tracking and map navigation](parity-workflow-tracking.md). A **minimap** above the zoom buttons shows the whole world, with a white frame around the area the map shows. Click, tap or drag on it to move the map there, or focus it and use the arrow keys (Shift for bigger steps) and Home. The folded-map button folds it away; on phones it starts folded. Turn it off entirely with **Show minimap** in the View panel; the choice is kept per browser and is on by default. View → Train tracking now opens the View panel at its train list. A followed train is followed again after a lost connection comes back, and moving the map with the minimap stops following, as dragging does. Protocol and saves are unchanged.

**P9-06 map view options — 7 December:** [Map view options](parity-workflow-map-view.md). The View panel's **Height cut** slider now uses ExAV's labels: None (なし) shows every level, Surface (地表) cuts at the water level, and other levels count from the water. On the map, Shift+wheel or Alt/Option with − / + steps the cut one level; the plain wheel and keys still zoom. Drag with any mouse button or one finger in any tool to pan once the pointer has moved more than 5 pixels; hold Ctrl or Shift to pan twice as far, or both for four times. Two new View switches, **Show trees** (on by default) and **Show drawing range (debug)** (off by default), are kept per browser.

**P9-05 day, night and seasons — 7 December:** [Appearance modes](parity-workflow-appearance.md). In the View panel, **Day and night** offers Follow clock (the default), Always day and Always night, and **Season** offers Follow calendar (the default) or Always spring, summer, autumn or winter. These replace the Night and Winter switches. Following the clock, the map turns to night at 18:00 and back to day at 06:00, and a new season appears at 06:00 on its first day, as in ExAV. Building and train previews change with the map. Every player chooses for their own browser, including Observers; the choice is remembered after a reload and never affects other players or the saved game. Protocol and saves are unchanged.

**P9-04 clock speeds — 7 December:** [Clock speeds and fast mode](parity-workflow-clock.md). The Time button pauses and resumes, and its ▾ chooses Pause, Slowest, Slower, Slow, Normal, Fast or the new Fastest (8×), with the current one checked. Choosing a speed also resumes a paused game. Only the Owner changes the speed; Operators can pause and resume. The Japanese game clock now reads like ExAV's (`1年4月1日(土)  8時00分`). Wire **protocol 18**; saves are unchanged.

**P9-03 menus and shortcuts — 7 December:** [Menu, toolbar and shortcut equivalence](parity-workflow-menus.md). ExAV's seven menus now sit under four command-bar menus: Game (File, Settings, Help), View, Railway and Construction (Road, Construction). Each keeps ExAV's item order, and narrow screens get one Menu button listing the four. Every tool strip task has a menu item that opens the same task. Items such as Footbridge, Ground cover, Land trading, the terrain scopes, the three speed-limit sections and the Trains pages open in that mode. Ctrl+Q leaves the game and Ctrl+M focuses the map. The bank and securities logos that ExAV shipped but never showed appear beside Bank counter and Stock market. No simulation, protocol, save or content change.

## P8: economy

**P8 integrated acceptance — 6 December:** [Economy acceptance](parity-p8-acceptance.md) closes bundled browser/portable economy scope. Reports, histories, the balance sheet, bankruptcy, subsidiaries, the bank, the stock market and the soccer stadium match independent models, including across save and reopen. Every registered contribution is implemented or has an owner decision. The [P8 economy handoff](parity-p8-economy-handoff.md) gives P9 the economy action map and help facts, P10 the desktop economy import obligations and P11 the capacity findings. P8-26 capacity stays partial and moves to P11; Save 14/protocol 17 and limits are unchanged.

**P8-27 economy delivery audit — 6 December:** [Economy content, distribution and bilingual reconciliation](parity-economy-delivery.md) binds all 13 economy declarations, 10 operations, 325 source controls, 43 decisions, 122 stock records, 15 clock registrations, 898 source literals and 141 catalog strings to current implementation and runtime witnesses, with English and Japanese wording checked. Two converted menu icons (bank, stock market) are not drawn and go to P9. Save 14/protocol 17 are unchanged; P8-26 measurements moved to P11; P8 acceptance is linked above, and P9, P10 and P11 findings remain.

**P8-25 economy recovery — 6 December:** no new controls. The bank, stock market, subsidiary market and stadium now survive restarts without a change in the result. Closing the server normally, killing it, restoring a backup and reopening a saved game around a stadium game, a company listing, a stock update or the April 1 year end all lead to the same world, minute for minute, as an uninterrupted game. Loan and deposit due dates are checked on a shorter-term test world against an independent calculation. Corrupt, mismatched or oversized saves are refused and leave the running game and your saved files unchanged. See [economy continuation](parity-economy-continuation.md).

**P8-24 economy multiplayer and rollback regression — 6 December:** no new controls. Banking, stock trading, subsidiary trades and the stadium now have a regression suite for players sharing one game. Observers cannot trade, and only the Owner changes the bankruptcy rule. Two players who review the same bank, share, company or stadium offer get one result and one "stale" refusal, never a double booking. A reply that is lost on the way is replayed rather than executed twice, even after the market has closed. A failure in any of the eleven economy timers (loan and deposit dates, stock updates and every stadium event) leaves the world exactly as it was a minute earlier. See [economy regression](parity-economy-regression.md).

**P8-23 integrated economy — 6 December:** no new controls. The bank, stock market, subsidiary trading and soccer stadium now run together in one city across the April 1 fiscal year end. Its sales report, balance sheet, bankbook, stock holdings and stadium results match the figures worked out independently. At April 1 each category's year moves into **Last year**. See [integrated economic scenario](parity-economy-integrated.md).

**P8-22 registration closure — 6 December:** no new controls. Every feature the original game registers through its plug-ins now works in the browser or has a named owner decision: Manual driving stays removed, background music stays deferred, and the debug window stays excluded. Railway, road and subsidiary costs and sales, including train resale, show in the sales report under the same categories as in the original game. The game manual will be a separate website that also fits small screens, so the game can show it in a dialog. See [registered-contribution closure](parity-economy-registrations.md).

**P8-21 balance sheet — 6 December:** **Balance sheet** in the Game menu now values what your company holds. Asset value adds up your funds, bank deposits, stocks at today's price, owned subsidiaries at their market price, owned land at what selling it would earn and trains at what selling them would earn. Liabilities are your bank loans, and net position is the difference. The original game only showed sample figures here, so the panel is marked as a port adaptation. Every role can read it, and it updates as the game runs. See [computed balance sheet](parity-economy-balance-sheet.md).

**P8-20 stadium passengers — 6 December:** a soccer stadium now fills nearby stations after each game. From one to three hours after kickoff, every station within 20 cells shares a third of the audience, with no upper limit; at other times the stadium supplies 10. Run a train through such a station after a game to carry a packed crowd and earn its fares. The crowd also counts in the station's transport logs, which city development reads. Station information shows the current demand and waiting passengers. See [stadium passenger service](parity-economy-stadium-service.md).

**P8-19 stadium properties — 6 December:** select a finished soccer stadium with Inspect to open its properties, as in ExAV's stadium dialog. You can name the stadium and the team. The panel lists recent results (date, opponent, score, attendance) and upcoming games. It also shows the season's wins, losses and draws and the team's strength and popularity. Boost team PR and Reinforce the team cost ¥10,000,000 each, after a review and Confirm. Names are shared by all players. A name you are editing is kept while games are played; if another player renames the stadium first, you are told to start again. Observers can look but not change anything. All text is in English and Japanese; the 18 opponent teams keep their Japanese names, and English shows parody names built on the real cities (nine of them, such as Osaka Gophers and Urawa Mets, return from the old English release). See [stadium properties](parity-economy-stadium-properties.md).

**P8-18 soccer seasons — 6 December:** a finished stadium now plays its seasons as in ExAV. It holds four weekend games, then one game a week. Games played in December skip ahead to March. Each game draws an opponent, a score and an attendance. The stadium pays ¥40,000,000 per game and earns ¥2,000 per spectator under the soccer team account. Spectators reach nearby stations after the match. Strength and popularity fall every 30 days, and the season record resets each January. Three seeded worlds were run for more than two seasons each and matched an independent model game by game. Saves continue exactly. Team properties and results come in the next step. See [stadium seasons](parity-economy-season.md).

**P8-17 soccer stadium — 6 December:** choose **Soccer stadium** on the toolbar (shortcut K) to build a 10 × 6 stadium on level ground. Starting construction costs nothing; when the stadium is finished it pays its ¥330,000,000 price under the soccer team account, schedules its first four weekend games and starts sending passengers to stations within 20 squares. The same tool's Remove mode demolishes a finished stadium for ¥30,000,000, as ExAV does, and ends its games. Team properties and season results come in the next steps. See [stadium construction](parity-economy-stadium-construction.md).

**P8-16 stock market and holdings — 5 December:** open **Stock market** from the Game menu to see every listed company grouped by sector, with its price per share, the change since yesterday, a daily or monthly price chart, and your holding. Choose a company to buy or sell: the commission and total update as you type, and Buy or Sell checks the market and trades only after you confirm. The market now trades only on weekdays from 09:00 to 17:00 (an owner decision; ExAV traded at any hour); outside those hours the panel shows when it opens. **Stock holdings** lists what you own with its book cost, market value and gain, and opens the market on a holding. Market news lists the newest 16 economic events, and an event about a company you hold, or about the whole economy, shows a notice for everyone. Saves now use Save 14 (protocol 17); Save 13 files are no longer accepted.

**P8-15 stock trading rules — 5 December:** you can now buy and sell shares in the listed companies, in units of 100 shares at the current price, at any hour (as in ExAV the market status is only a label). Each trade pays a 1% commission and moves the company's price by the traded share of its stock; your average cost includes the commission and is kept when you sell. Trades are booked under Others. A purchase is limited to what the MAX button would allow with your current cash, and a trade whose price has moved since you checked it (another player traded, or the three-hourly update repriced it) must be checked again. As an owner-approved correction, very large trades no longer overflow. The stock market and holdings panels arrive in P8-16. See [stock trading](parity-economy-stock-trading.md). Protocol 16 and Save 13 are unchanged.

**P8-14 stock market simulation — 5 December:** the stock market now runs. Every railway world opens ExAV's stock market on its first running minute: business-type and company trends, six-hourly price updates (01:00 and 04:00 slots), daily and monthly price candles, month-start company accounts and the nine economic events, all drawn in the original order from the world's saved random streams. Prices follow an independent model exactly for more than a year. A save continues exactly, and a failed minute rolls back whole. There is still no stock panel or trading (P8-15/16) and no event news. Save 13 and protocol 16 are unchanged, and saves from P8-13 open their market on their next minute. See [stock simulation](parity-economy-stock-simulation.md).

**P8-13 stock market data — 5 December:** the bundled catalog now carries ExAV's stock market data: 39 business types, 71 listed companies and 9 economic events, in the original load order, ready for the stock market's simulation. Nothing in the game uses it yet, and there is no new panel. Sector and company names have English names (the fictional companies are romanized). See [stock market content](parity-economy-stock-content.md). **The bundled catalog's identity changed**, so saves and checkpoints made with the previous build are refused as incompatible (the format is still Save 13 and protocol 16). Rebuild the server and client together.

**P8-12 bank counter and bankbook — 5 December:** **Game ▸ Bank counter** (銀行窓口) has ExAV's four tabs: **Borrow** for 1, 3 or 5 years up to your limit, **Repay** selected loans, **Fixed deposit** (with 95/75/50/25% of funds) and **Cancel deposit** now or at maturity. Each shows the term, rate and interest first and acts only after you confirm; an amount above the limit, your funds or what you owe is reduced with the original message. The counter is open on weekdays from 09:00 to 17:00 and shows when it next opens. **Game ▸ Loans and deposits** (借入金・預金一覧) lists every loan and deposit with its dates, rate, current amount and amount at maturity. Thirty days before a loan is due, every player sees a dismissible notice. Observers can look but not transact. See [bank counter and bankbook](parity-economy-bank-counter.md). Protocol 16 and Save 13 are unchanged.

**P8-11 bank rules — 5 December:** every world now has ExAV's bank. On weekdays from 09:00 to 17:00 you can borrow for 1, 3 or 5 years, up to 5,000,000,000 minus what you owe; repay selected loans early; put money into a fixed deposit for 1, 3 or 5 years; and cancel a deposit now or at maturity. Rates and interest follow ExAV, all under Others. Loans fall due and deposits mature or renew on schedule, even when the bank is closed. As owner-approved corrections, a loan repaid early is no longer charged again at its due date, a cancelled deposit no longer renews or pays out twice, and the debt total no longer goes negative after a full repayment. The counter and bankbook panels arrive in P8-12. See [the bank](parity-economy-bank.md). Protocol 16 and Save 13 are unchanged.

**P8-10 subsidiary trading — 4 December:** **Game ▸ Subsidiary trading** (子会社売買) lists the companies your railway owns (**Own companies**, 自社) and the companies for sale (**Other companies**, 他社, newest first), with each company's valuation, profit, sales and expenses. **Go to** shows the building on your map and **Details** opens it in the inspector, which now also shows whether a building is your subsidiary and its valuation. **Buy** and **Sell** check the current price and trade only after you confirm. If someone else trades the company or it is repriced first, you are asked to check it again. Lists update live for every player. Observers can look but not trade. See [subsidiary trading](parity-economy-market.md). Protocol 16 and Save 13 are unchanged.

**P8-09 subsidiary market rules — 4 December:** every city now has ExAV's subsidiary market. When a company that you do not own is repriced (every 14–28 days), it has a one-in-ten chance to go on sale; a company on sale leaves the market at its next repricing. You can buy a company on sale and sell one you own at its current market price, booked under Subsidiaries. A building you own is protected from development, and selling it removes that protection (half buildings stay protected). As an owner-approved correction, a company's price is now its current valuation; in ExAV it grew at every repricing. The market panel arrives in P8-10. See [the subsidiary market](parity-economy-subsidiaries.md). Protocol 16 and Save 13 are unchanged.

**P8-08 bankruptcy settings — 4 December:** Settings ▸ **Bankruptcy** (破産) has the source's two options. **Show a message on bankruptcy** is a setting of each browser. **Funds added automatically on bankruptcy** (¥10,000,000,000, ¥100,000,000,000 or ¥1,000,000,000,000) is a rule of the world that only the Owner applies; it affects later payments only. Each payment that needs a top-up shows one dismissible notice to every player who has the message on, giving the number of top-ups. See [bankruptcy settings and notification](parity-economy-bankruptcy.md). This is **protocol 16**: update the server and the browser client together. Save 13 is unchanged.

**P8-07 sales histories — 4 December:** the sales report's **Past 30 days** (過去30日) and **Past 12 months** (過去12ヶ月) buttons open the 30-day and 12-month sales histories, with Sales/Expenses/Balance modes and a separate per-browser category list for each history. They update live on any booking and at midnight. See the [daily and monthly histories](parity-economy-history.md). The read-only `/api/economy/account-history` query is additive within protocol 15; Save 13 is unchanged.

**P8-06 sales report — 4 December:** Game ▸ **Sales report** (売上レポート) shows funds, bank borrowings, and each account category's sales, expenses and balance for today, yesterday, this/last month and this/last fiscal year (April 1). It updates live on any player's booking and at midnight. Each browser chooses its own displayed categories. See the [account summary report](parity-economy-report.md). The report adds the read-only `/api/economy/accounts` query within protocol 15; Save 13 is unchanged.

**P8-05 economy saves and transport — 4 December:** [Economy transport](parity-economy-transport.md) saves and publishes the subsidiary market, bank, stock market and stadiums, and live games accept them. **Saves are now Save 13 and the wire is protocol 15**; Save 12 files and checkpoints are rejected without conversion, so back them up before deploying (worlds without economy state differ only in the version). A read-only economy quote (`/api/economy/preview`) and the stadium reinforce/PR command (`investStadium`) are server-side only; no economy panel exists yet.

**P8-04 economy scheduler — 4 December:** [Economy scheduler](parity-economy-scheduler.md) runs stadium seasons, bank maturities and warnings, and subsidiary market listing on the shared clock, in source order, with source draws and bookings. Removing an owner cancels its economy timers in the same step. This is still detached: saves, the wire and live sessions do not carry economy state yet (P8-05). Save 12/protocol 14 are unchanged.

**P8-03 economy state — 3 December:** [Economy state](parity-economy-state.md) adds the fifth account genre (サッカーチーム). **Saves are now Save 12 and the wire is protocol 14**; Save 11 files and checkpoints are rejected without conversion, so back them up before deploying. Detached subsidiary-market, bank, stock and stadium state is defined and validated, but nothing in the game uses it yet.

## P7: city

**P7 integrated acceptance — 1 December:** [City acceptance](parity-p7-acceptance.md) closes bundled browser/portable city scope: a legal mixed city grows from real producers, passenger feedback and source development rules, with every bundled family built or explicitly disposed. The [P8 handoff](parity-p8-city-handoff.md) names the ownership/valuation, booking, station-score/settings and special-provider interfaces. P8 economy/stadium, P10 imports, native/optional fidelity and the P11 capacity findings (CITY-CAP-002/BUDGET, browser city capacity) remain open; Save11/protocol13 and limits are unchanged.

**P7-33 city delivery audit — 1 December:** The [archived city delivery audit](parity-city-delivery.md) records 209 city declarations, 200 structure, ground and road recipes, 16 operations and 215 source controls at delivery. The recorded amd64 and arm64 image checks and local publish passed.

**Account history — 29 November.** As in the source, worlds keep fixed-size per-genre
day/month/fiscal-year totals instead of an ever-growing ledger. Save 11 retains the
newest 8,192 account entries and folds older ones into an optional baseline, so a full
journal no longer stops the clock or construction. Protocol 13 makes the live journal
cursor the last booked sequence. [Account contract](parity-railway-booking.md)

**Live performance — 28 November.** Protocol 12 sends keyed mixed-state changes.
The live projection carries cash and a journal cursor. Save 11 retains the
journal and heat buffers. Deploy the matching server and web build together.
[Contract, verification and measurements](../developer/web-live-performance.md)

**P7-18 ricefields — 17 November:** [Ricefield authoring and calendar lifecycle](parity-ricefields.md)
adds both source styles to EN/JA Land and ground cover (`O`), exact rectangle
edge/corner art, the source’s successful-cell plus full-area charges, real
agricultural listeners, free removal and exact peer/save/restart continuation.

**P7-17 forest authoring — 17 November:** [P7-17 forest authoring](parity-forest-authoring.md) adds all18 bundled
forest treatments to Land and ground cover (`O`), with paid rectangle planting,
owned slope replanting, EN/JA source-art previews and free forest removal.
Forests retain realized scatter and source seasonal art without aging or growth.

See also [P7-12 catalog workflows](parity-city-catalog.md) and [P7-15 land trading](parity-land-trading.md).

## P6: stations and passengers

**P6 integrated acceptance — 11 November:** [Station/passenger acceptance](parity-p6-acceptance.md) closes bundled browser/portable scope with controlled population supply. [P7/P8 handoff](parity-p7-p8-station-handoff.md) specifies provider/listener/effect and booking/statistics consumers. Every bundled station definition now has EN/JA construction and exact reopen evidence. P7 city producers, P8 economy, P10 imports and native/optional/P11 performance gates remain open; Save10/protocol9 and limits are unchanged.

**P6-27 delivery audit:** The [archived station delivery audit](parity-station-delivery.md) records 99 declarations, 149 platform, passage and stair selectors, 12 operations and 78 source controls at delivery.

**P6-23 station information:** [Information, Station List and stop diagnosis](parity-station-information.md) adds Game → Station list and live picked station/platform information in EN/JA. The sorted list retains stable IDs through renames, offers Move and properties, and updates today/yesterday boarding, alighting and train calls. Read-only authoritative queries distinguish demand from waiting and show source averages, host/stop-index problems, Pass, forwarding and zero supply. Existing station labels remain local; midnight and exact reopen retain the same state.

**P6-22 station timetables:** [Shared station/controller evidence](parity-station-controllers.md) adds TAT configuration to picked stations and connected platforms. Platforms share the resolved station location, including chained connections; real stops re-resolve the current train/group controller. EN/JA workflows cover independent stations, timetable companion files, live reassignment, peer removal/rebuild and exact save/checkpoint continuation.

**P6-21 passenger service:** [Complete two-station browser scenario](parity-passenger-service.md) constructs real stations/platforms, buys and deploys a train, and verifies Simple stops, 150% packed occupancy, exact fares, zero supply and host reconnection in EN desktop/eastbound and JA narrow touch/westbound workflows. Two peers and save/reopen/checkpoint replay retain exact successors. Supply is explicitly controlled; city producers remain P7.

**P6-20 departure bells:** [Committed events and local playback](parity-departure-bells.md) deliver the selected platform bell once to eligible live peers, after state publication. Gesture, local sound, visibility and viewport settings gate playback; duplicate receipts/delivery and join/reconnect/reopen cannot replay history. Six independent previews remain available; BGM stays deferred. Current wire: protocol9; saves: Save10.

**P6-19 real yard service:** [Yard dispatch and fleet integration](parity-station-yards.md) connects actual slim/wide platform stops to each train's current shared controller and resolved station. Simple waits 30 minutes, unloads on its first positive call and boards on departure from current controlled catchment demand. Station logs, passengers, fares, movement occupancy, costs and callbacks publish atomically and continue through Save10/protocol8 reopen. Departure audio is delivered by P6-20; constructible city demand remains P7.

**P6-16 demand boundary:** [Population providers and catchment](parity-station-demand.md) implement all42 source tables, nested/calendar queries, ordinary/special sharing and actual-owner listener lifecycle. Controlled inputs and separate asymmetric listener edges survive Save10/protocol8 and peer restart. Constructible city sources remain P7; hourly statistics and passenger arithmetic are delivered by P6-17/18.

**P6-14 cosmetic passages:** [Passage construction](parity-passages.md) adds concrete, brown wood and green wood with free authoritative previews, Place/Remove and EN/JA coordinate/map workflows. Source endpoint and neighboring-width rules retain exact appearance through saves and peers; logical station connections and passenger service remain unchanged. Empty source paths create no floating rails.

**P6-13 wide-platform tracks:** [Lane editing and safe demolition](parity-platform-lanes.md) adds either track from the platform inspector, with a free authoritative preview and confirmation in EN/JA. Removing a lane restores normal rails and preserves accessories and speed limits. Moving/waiting trains prevent occupied lane/platform demolition; station removal preserves its platforms and trains while disconnecting hosts. Both/one/no-lane states survive exact peer reopen and restart.

**P6-12 platform properties:** [Platform editing and logical connections](parity-platform-properties.md) adds independent names, authoritative host selection/disconnection, resolved stations and exact per-platform bell choices to the inspector in EN/JA. Dirty drafts survive peer conflicts until Reset; local bell preview never submits properties. Save10/protocol8 retain exact names, host graphs and bell IDs. Wide-only lane controls now support P6-13 track changes; passenger service and departure events remain later P6 work.

**P6-11 station hosts:** [Host discovery and graph continuation](parity-station-hosts.md) connects newly constructed slim/wide platforms to actual stations using the source range and an explicit stable station-ID choice. The detached domain supports connected-platform parents, recursive disconnection and reparenting; removal/rebuild does not rehost existing platforms. EN/JA help, peer graphs and exact save/restart retain Save10/protocol8. Connection editing is now available through platform properties; passenger service remains a later P6 step.

**P6-09/10 playable platforms:** [Slim platforms](parity-thin-platforms.md) and [wide platforms](parity-wide-platforms.md) add roof choices or one/two yard lanes, four directions, length 1–100, EN/JA map/coordinate placement, exact previews, rail attachment/restoration, free confirmed removal and daily upkeep. [Station buildings and name editing](parity-station-browser.md) remain available.

## P5: trains

**P5-26 moving-fleet integration:** [Cross-tool and lifecycle regression](parity-fleet-cross-tool.md)
uses purchased three-car trains to verify construction protection, source-specific
skips and charges, peer movement, stale previews, receipts and replacement. It
also fixes missing car pixels/picks after offscreen movement and panning.

**P5-25 train information and colors:** [Information, local tracking and color settings](parity-train-information.md)
add a nested train selector under **View**, actual state/capacity/passengers and
shared controller details. **Move to train** frames once; **Follow train** follows
the current head through movement, reversal and Outside return. Panning stops
following; zoom preserves it. View also offers local train-name visibility, font,
size and color. **Settings → Color-test train settings** previews seven templates
by day/night and copies/exports `colorMap` XML. Confirmed Apply saves a shared
world-local palette for all color-test trains; preview/export stays local.

**P5-10 purchase and owned stock:** [Bilingual trading workflows](parity-fleet-browser.md)
now provide Game → Trains, source previews/search, authoritative purchase/sale
quotes, owned inventory and revision-fenced names. Deployment controls remain P5-11.

**P5-09 moving stock art:** [Exact car poses, occlusion and picking](parity-moving-stock-art.md)
now render deployed stock through the live terrain/rail scene, with curve/ramp
offsets, reversed formations, stable car inspection and retained redraws.
Deployment browser controls remain P5-11.

**P5-06 trading domain:** [Atomic purchase, inventory and resale](parity-fleet-trading.md)
now quote exact formations/quantities, create timestamped stock and book purchases
or resale revenue with durable fleet/callback cleanup. Browser trading controls are delivered by P5-10; deployment controls remain P5-11.

**P5-05 fleet foundation:** [Save10/protocol8 fleet persistence and transport](parity-fleet-transport.md)
add complete fleet/controller/group graphs, location-keyed harbor data and explicit
callback queues. Save8 is retired; train commands and movement retain their P5 owners.

## P4: railway construction

**P4-05 mixed infrastructure:** [Save10/protocol8 mixed persistence and dispatch](parity-railway-persistence.md)
now preserve railway components, booking and shared allocator alongside terrain.
Save1–7 are unsupported and preserved under the current-format-only policy.

[P4-07 construction](parity-railway-construction.md) now validates actual terrain, reclamation and automatic piers,
and stages source-priced normal-rail build/removal atomically.

[P4-08 rendering](parity-railway-rendering.md) displays saved rails and piers through bundled art,
terrain cuts and English/Japanese inspection.

[P4-09 Track](parity-normal-rail-tool.md) now builds/removes normal routes:
choose a start point, move the pointer for a live route preview, and click the
endpoint to build the complete route. Shift-click adds intermediate nodes, up to 10 points including the start
and end; Shift-click an existing intermediate node to remove it. Click or Shift-click the start
node to close and build a legal loop. XY coordinates, automatic start-level detection and a manual height are
also supported. Coordinate entry retains the preview and Confirm workflow.
Review exact cost/losses in the live preview before placing the route. Closest legal route compares two shortest eight-direction paths;
longer detours and roads remain future work. New worlds gain mixed railway state
on their first successful railway confirmation.

[P4-11 Slope](parity-slope-tool.md) adds the distinct EN/JA ramp task:
choose a cardinal uphill direction and lower base (map or keyboard), review all
eight occupied cells, actual source cost and pier losses, then confirm. Removal
resolves any member, including invisible fillers, to its whole ramp. Surface/
underground art, stored ground holes and height cuts use the same live renderer.
Flat-to-slope-to-elevated networks save and reopen exactly.

[P4-12 Bridge](parity-bridge-tool.md) adds the EN/JA **Bridge** task (**B**):
cardinal endpoint snapping, source begin/middle/end art, alternating top/body piers,
actual inclusive-cell booking and explicit support losses. Compatible rails stay
in place; dry land is allowed. Preview, confirm, remove and save/reopen use the
same authoritative mixed-world boundary.

[P4-13 Girder viaduct](parity-girder-tool.md) adds the EN/JA **Girder viaduct** task (**V**):
eight-way straight snapping, every-cell above-ground validation, four exact
before-car orientations and default piers beneath every new rail. Compatible
rails retain their identities. Preview, inclusive source booking, confirmation,
removal and exact save/reopen use the shared special-rail task. Auto selects an
elevated starting height for isolated spans; changing a draft’s height refreshes
its authoritative preview and confirmation.

[P4-15 Train garage](parity-garage-tool.md) adds the EN/JA **Train garage** task (**H**):
ground-level cardinal garage tracks, compatible-track replacement, exact background/foreground
art, and protected conversion back to ordinary rail. Preview explains the source's half-open
removal and repeated-subtotal billing. Trains traverse garage rails without simulated maintenance.

[P4-17 Electric poles](parity-pole-tool.md) adds the EN/JA **Electric poles** task (**E**):
all four bundled types, track-derived cardinal orientation, exact before/after art,
point preview/confirm, accessory replacement/removal and zero booking. View can
hide poles locally. Poles are visual accessories without simulated electrification.

[P4-16 Signals](parity-signal-tool.md) adds the EN/JA **Signals** task (**F**):
three-aspect and shunting signals in four directions, point placement on empty or
ordinary track, protected removal restoring normal rail, exact bundled art and
zero booking. [P5-24 signal integration](parity-fleet-signals.md) uses each
passing train's effective shared controller. Select a signal on the map or use
the controller manager to configure its location in a chosen timetable. Simple
passes without waiting; signals exchange no passengers. Save/reopen retains the
settings and pending waits, with no controller assigned to the signal itself.

[P4-14 Tunnel](parity-tunnel-tool.md) adds the EN/JA **Tunnel** task (**U**):
cardinal routes through actual Mountains, mixed tunnel/ordinary rail, saved
corner restoration and source before/after artwork. Construction charges only
new cells; removal excludes the destination and preserves ordinary gap rails.
Preview/confirm, underground cuts/picking and exact save/reopen/restoration share
the authoritative mixed-world boundary. Portal selection also accepts one cell
before or inside either mountainside; automatic height can adjust by one level.
The preview shows the resolved path and actual cost before confirmation.

[P4-18 Railway accessories](parity-stationary-tool.md) adds **Railway
accessories / 鉄道アクセサリ (A)**: all 54 bundled decorative piers and signal
boxes, exact variant previews, ground placement and source construction sites.
Shared time advances weekday work; completion charges the source price. Whole
removal costs 500,000 per ground cell under Subsidiaries; cancelling a site is
free. Progress, callbacks and random state save/reopen exactly. These decorative
objects do not support track or control trains.

[P4-19 Speed limits](parity-speed-limits.md) adds **Speed limits / 速度制限
(L)**: level ranges and four-position cardinal slope sections, Low/Medium/Fast,
current-limit readouts, original icon overlays and zero-cost removal. Membership
is saved per world, rejects overlapping sections and follows Traffic-cell deletion.
View can hide/show icons locally; opening the task preserves shared time.
The [P5 handoff](speed-limit-handoff.json) records prior-head-location
and numeric-speed boundaries; train-motion timing remains P5.

[Building catalog](../developer/building-catalog.md) is available from **Game → Building
catalog**, with City buildings, Signals, Railway accessories and Stations. Browse
or search source-art cards independently, or open either building tool to show
its category beside the map. Selecting a card replaces the former object dropdown;
accessory variants are grouped into nine entries with inline variant buttons,
and signal cards offer inline direction buttons. Map targeting, preview and
confirmation stay in the building tool.
The catalog supports English/Japanese and a compact expandable phone layout.
Cards and railway object inspection show the original XML plugin author/title.

[P4-20 Cross-tool integration](parity-cross-tool.md) keeps terrain tools
available in railway worlds. They protect occupied cells, share the entity
allocator and preserve tunnel/terrace backups. A peer railway edit invalidates an
open terrain preview. Rail/road crossing and protected car/platform interfaces
are verified with trusted fixtures; their real gameplay remains P5/P6/P7.

[P4-24 Integrated acceptance](parity-p4-acceptance.md) reconciles railway
delivery and focused smoke evidence. P4 is accepted at browser/portable
infrastructure scope; the owner deferred P4-CAP-001/002 latency/completion findings
to P11 integrated performance work, including possible map-size-limit reassessment. The
[P5 railway handoff](parity-p5-railway-handoff.md) supplies pinned topology,
guide/zdiff, occupancy, signal/controller and speed contracts with legal witnesses;
moving-train runtime acceptance remains P5.

[P4-23 Railway capacity](parity-railway-capacity.md) validates the proposed
city ring modules and a connected railway-only network at1500×1090×45. The current
limits are 65,536 railway voxels and 8,192 durable accounting entries, also subject
to route, occupancy and byte admission. These are separate from future train,
station and population budgets. Rejected edits preserve the world and show
separate EN/JA railway-space and construction-history messages; reopening a save
does not reset a full history. The report records local/100ms-RTT measurements,
explicit P4 latency misses and Linux save/checkpoint restart evidence.

## P1–P3: world, clock and terrain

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
[pre-rendered PC-98 OPNA recordings](../web-audio-policy.md) (owner decision,
15 December 2026): Ambient, now and then, or one chosen track looped gaplessly, with a
local choice and volume. The
earlier runtime TinySynth experiment was removed after audible pops and crackles. English/Japanese text uses a shared language registry with
separate translation files; see [adding or updating a language](../localization.md)
and [P2 acceptance evidence](parity-p2-acceptance.md).
See [P1-02 clock and scheduler](parity-clock.md) and
[P1-03 random streams](parity-random.md) and
[P1-04 spatial contracts](parity-spatial-contracts.md).

[P3-16a capacity](parity-map-capacity.md) adds packed terrain/trees and interned definitions, coherent bounded snapshot chunks and viewport caches. The concrete parity target is 1500 × 1090 × 45 stored cells. Larger requests remain subject to measured work/memory/byte/deadline admission. Save 10 is the only supported save format; Saves 1–9 are retired without conversion under the current-format policy. Terrain content identities and source algorithms are unchanged.

[P3 integrated acceptance and P4 handoff](parity-p3-acceptance.md) covers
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
See [the reference-world delivery](parity-reference-world.md).

P3 now has [source terrain semantics](parity-terrain-contract.md) and
[world-creation requests, stage seeds and measured admission budgets](parity-world-creation-contract.md).
[Canonical terrain state](parity-terrain-state.md) now includes ground,
quarter corners, water, decorations and zero-rail worlds. Owners can now use
**Game → New world** for flat empty worlds with name, stored H/V/Z dimensions,
global water, candidate preview and explicit replacement confirmation. [Terrain saves/transport](parity-terrain-transport.md)
and [rendering/picking](parity-terrain-rendering.md) are implemented;
[P3-06 empty-world creation](parity-empty-world.md) is implemented.
Empty H/V dimensions admit 1–2048, at most 1,700,000 stored cells, and Z1–64; Source defaults uses
30 × 42 × 6 stored cells and water1. [P3-07 heightmap creation](parity-heightmap.md)
adds opaque single-frame PNG/JPEG/BMP/GIF imports, image/terrain preview and reviewed
installed fixed maps. Heightmaps admit H/V1–2048 (at most 1,700,000 stored cells), Z1–64; image limits are
8 MiB, 4096 pixels per side and 4,194,304 total pixels. Imported terrain reopens
without its image. The [reviewed decoder](heightmap-decoder-review.md) is
pinned StbImageSharp 2.30.16 source under MIT, with bounded project-owned allocation
helpers and PNG preview encoding. Server/Docker notices retain its MIT grant;
SkiaSharp managed/native dependencies have been removed. FreeTrain's license is
unchanged. [P3-08 seeded relief](parity-seeded-relief.md) adds generated
plains/hills/mountains, seed and relief/scale/smoothness controls, detached preview
and exact confirmation. Generated admission is H/V16–2048 (at most 1,700,000 stored cells), Z8–64, water1…Z−4;
actual terrain and provenance reopen without regeneration. [P3-09 coasts](parity-coasts.md) adds islands,
independent world-compass coast directions, sea coverage targets (±5 percentage points),
actual surface-water metrics and bounded topology diagnostics, including full-size fixtures.
[P3-10 lakes and rivers](parity-water.md) adds gently irregular lake shores and smooth fractal river bends at the global water level, lake count/area and river direction/width/meander controls (None, North → South, East → West; matching coastal seas connect at the map boundary), EN/JA feedback and exact Save10 confirmation. Forests and starting areas are delivered in [P3-11](parity-forests.md): six species/18 ground treatments, source scatter, coverage/clustering/palette controls, connected level reservation and actual preview metrics. [P3-12 generation UX](parity-generation-ux.md) adds retained north-up/isometric previews, compass, measured presets and generation lifecycle feedback.
[P3-13 corner tools](parity-corner-terrain.md) add **Game → Modify terrain**:
Raise/Lower, source ground/corner picking, Ctrl reversal, Shift-drag or explicit
coordinate strokes, read-only legality/loss preview and one revalidated Confirm.
[Localized redraw](parity-terrain-rendering.md#localized-terrain-redraw--1-november-2026)
keeps validated snapshot identity and repaints changed terrain plus overlapping scenery.
[P3-14 rectangle tools](parity-rectangle-terrain.md) add normalized two-point
or coordinate rectangles, source Raise/Excavate profiles, explicit Repair,
Ctrl repair/Shift upper profile, per-site skips and one atomic confirmation.
Selections admit at most 64 inclusive cells; Repair includes the far edges while
Raise/Excavate operate on shared corners before those edges.
[P3-15 terraces and cliffs](parity-terraces.md) add separate Place/Remove terrace and Make/Restore cut actions, source voxel targeting, exact corner backups and explicit forest/ownership-loss previews. Changes preserve actual Save10 continuation. Full-size editing has [P3-17 acceptance](parity-p3-acceptance.md);
resource-heavy authoritative edits retain the documented 250 ms target miss.

## Source policy and P0

The full-game parity target is stable **FreeTrain ExAV 2.1.1.12**, archive
[freetrain-exav-archive](https://github.com/oscarcs/freetrain-exav-archive).
The regression-only spatial reference uses source normal rail patterns. The connection screen
shows a separate synthetic 48×96 coastal terrain landscape, using canonical
quarter slopes, water, forests and terraces, plus a decorative coastal railway
loop and locally animated train. The lowest beach level is tree-free; the demo
has no creek. It never enters the game session or save path. Historical prototype assets retain prototype provenance. [P2-01 canonical preparation](parity-bundled-preparation.md)
now supplies pinned bundled inputs, converted surfaces and a prepared metadata
registry. [P2-02 executable recipes and gallery](parity-recipes.md)
and [P2-03 runtime plugin loading](parity-plugin-startup.md) are implemented;
[remaining acceptance and deferrals](parity-p2-acceptance.md) are tracked separately. P0-01 ExAV
discovery, P0-02 content and P0-03 workflow/scope reconciliation, P0-04/P0-05 source
specifications and [P0-06 scenario specification](parity-scenarios.md) are
complete. [P0-07 coverage and phase estimates](parity-report.md) are published;
[P0-08 optional V2 source review and launch/credits specification](parity-optional-plugins.md)
is complete. [P0-09 authority/scope integration](parity-exav-integration.md)
is complete at source level. [P0 coverage is closed](parity-phase-gates.md); P1 and runtime/native acceptance remain open. See
[the source inventory](parity-exav-inventory.md) and
[maintained source policy](feature-parity.md).

Keep LGPL bundled content separate from the non-LGPL V2 additional set, canonical
[https://github.com/FreeTrain-Online/additional-plugins-nonfree]. Startup support
uses explicit repeatable `--plugin-dir` arguments. Plugin list shows the
localized title of each enabled set from its `plugin-set.xml`.
See [the implemented loading/credits interface and source diagnostics](parity-plugin-startup.md).
The [P12-02 conversion record](parity-additional-plugin-set.md) tracks
the current AdditionalPluginSet recipes, source repairs and full-pack blockers.
