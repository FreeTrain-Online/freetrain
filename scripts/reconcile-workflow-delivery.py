#!/usr/bin/env python3
"""Reconcile P9 workflow delivery over the immutable P9-01 review and P9-02 fixtures.

Delivered slices: P9-03 (menus, toolbar, shortcuts), P9-04 (clock speeds and fast mode;
its Fastest gate is re-derived from doc/parity/clock-rate-results.json, the recorded
TerrainTransportProbe --clock-rates measurements), P9-05 (appearance modes, joined to
the P9-02 appearanceState/appearanceSwitch fixtures) and P9-06 (map view options, joined to the
P9-02 heightCut, pan and options fixtures), P9-07 (train tracking, View → Map and the embedded
minimap; P9-02 has no fixture family for it, so the record binds actions, rows and the local minimap
switch read from its production module), P9-08 (messages and error presentation, joined to the
P9-02 messages fixtures and the message options, with the status-line timing re-derived in closed
form, plus the owner-directed news ticker) and P9-09 (sound effects, joined to the P9-02
repeatableEffects and effectTriggers fixtures and the sound option, with the repeat queue re-derived
in closed form and the served WAVs checked by scripts/effect-sounds.py --check) and P9-10 (catalog
completion; P9-02 has no fixture family for it, so the record binds the generic-selector closure
actions, the eleven selector families and the rows, each family checked against its production
category, task component and retired dropdown) and P9-11 (the category tree; the record binds the
CategoryTreeWnd closure actions and rows and re-derives the 252-category taxonomy's bundled emptiness
and id-derived parents from the prepared source), P9-12 (the remaining inspectors and management
residue), P9-13 (content diagnostics, About and support; the record checks each about.html surface,
About's lineage, the License notice, the save format and the generated plugin manifests) and P9-14
(settings and options closure, joined to the P9-02 options fixtures: every ConfigDialog action bound, every
option field scoped with its port default derived from the fixture, and every client storage key inventoried).

The P9-01 workflow review and the P9-02 fixtures are source specifications. This script
overlays runtime destinations on them, one P9 step at a time: every action the review
assigns to a delivered step is bound by exactly one rule to a production destination and
to executable witnesses, and the step's menu, toolbar and shortcut records are joined to
the literal fixture texts they implement. It imports no production code and runs
nothing; it only reads files, so a binding names a witness and never claims that it ran.
The Deno test web/tests/menu-registry.test.ts compares the production menu registry with
this record.

  python3 scripts/reconcile-workflow-delivery.py --write
  python3 scripts/reconcile-workflow-delivery.py --check
"""
import argparse
import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'doc/parity/workflow-delivery.json'
REVIEW = 'doc/parity/workflow-review.json'
FIXTURES = 'doc/parity/workflow-fixtures.json'
UI = 'web/src/'
UT = 'web/tests/'
BR = 'web/tests/browser/'
DOC = 'doc/web-parity-workflow-menus.md'
CLOCK_DOC = 'doc/web-parity-workflow-clock.md'
CLOCK_RESULTS = 'doc/parity/clock-rate-results.json'
APPEARANCE_DOC = 'doc/web-parity-workflow-appearance.md'
MAP_VIEW_DOC = 'doc/web-parity-workflow-map-view.md'
TRACKING_DOC = 'doc/web-parity-workflow-tracking.md'
MESSAGES_DOC = 'doc/web-parity-workflow-messages.md'
SOUND_DOC = 'doc/web-parity-workflow-sound.md'
CATALOG_DOC = 'doc/web-parity-workflow-catalog.md'
DELIVERED_STEPS = ('P9-03', 'P9-04')


def read(path):
    return json.loads((ROOT / path).read_bytes())


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


# Witnesses per destination. Existence closes the binding.
MENU = [UI + 'lib/game-ui.ts', UI + 'App.svelte', UI + 'style.css', UT + 'menu-registry.test.ts', BR + 'menus.spec.ts', DOC]
TOOLS = [UI + 'lib/game-ui.ts', UI + 'MapView.svelte', UI + 'App.svelte', UT + 'menu-registry.test.ts', BR + 'menus.spec.ts', DOC]
MODES = TOOLS + [UI + 'StationControls.svelte', UI + 'LandControls.svelte', UI + 'CornerTerrainControls.svelte',
                 UI + 'TrackControls.svelte', UI + 'FleetControls.svelte']
LAYOUT = [UI + 'App.svelte', UI + 'MapView.svelte', UI + 'PanelFrame.svelte', UI + 'style.css', BR + 'menus.spec.ts', DOC]
DESTINATIONS = {
    'menu-bar': ('Menu launchers: seven source menus under Game, View, Railway and Construction (game-ui.ts menuGroups, menuBar; P9-03-A09)', MENU),
    'menu-file': ('Game ▾ → File section: New world, Save and restore, Session, Leave game', MENU),
    'menu-view': ('View ▾: reports, lists, banking, shares, view options', MENU),
    'menu-rail': ('Railway ▾, one admissible plugin order (P9-F011)', MENU),
    'menu-construction': ('Construction ▾: Road and Construction sections', MENU),
    'menu-popup': ('A launcher opens its menu (aria-expanded, roving focus, Left/Right between menus, Escape)', MENU),
    'quit': ('menuQuit → Leave game, Ctrl+Q (P9-03-A01)', MENU),
    'new-world': ('menuItem_File_New → New world panel', MENU),
    'saves': ('File Open/Save → Save and restore panel (P9-03-A02)', MENU),
    'balance-sheet': ('menuItem_balanceSheet → Balance sheet panel', MENU),
    'options': ('menuItem_option → Settings panel', MENU),
    'track': ('Track task: tool strip Build track ↔ Railway → Track', TOOLS),
    'slope': ('Slope task: tool strip ↔ Railway → Slope', TOOLS),
    'station': ('Station task: tool strip ↔ Railway → Stations', TOOLS),
    'passage': ('Station task, footbridge page: Railway → Stations (P9-03-A14)', MODES),
    'stationary': ('Railway accessories task: tool strip ↔ Railway → Railway accessories', TOOLS),
    'fleet-place': ('Trains panel, owned trains page: tool strip Train placement ↔ Railway → Place trains (P9-03-A12)', MODES),
    'fleet-buy': ('Trains panel, purchase page: tool strip Train trading ↔ Railway → Buy trains (P9-03-A12)', MODES),
    'fleet-diagram': ('Trains panel, controller page: tool strip Diagram settings ↔ Railway → Controller manager (P9-03-A12)', MODES),
    'terrain': ('Terrain task: tool strip ↔ Construction → Modify terrain', MODES),
    'bulldoze': ('Remove task: tool strip ↔ Construction → Remove (P9-03-A03)', TOOLS),
    'ground': ('Land task, ground cover: Construction → Land and ground cover (P9-03-A14)', MODES),
    'land-trading': ('Land task, trading: tool strip ↔ Construction → Land and ground cover', MODES),
    'city': ('City buildings task: tool strip ↔ Construction → City buildings (runtime-bound toolbar index 10)', TOOLS),
    'special-items': ('Special rail, special structure and road items: tools in Railway/Construction/Road groups', TOOLS),
    'item-status': ('Hidden status-bar descriptions (P9-F010): no visible effect, nothing ported', MENU),
    'commands': ('Registry command execution: chooseMenu/requestTool/openPanel and the tool strip', MENU),
    'command-state': ('Command update state: derived disabled/pressed/expanded attributes', MENU),
    'shortcut-quit': ('Ctrl+Q → Leave game (menuShortcut)', MENU),
    'map-menu': ('Map-window items: 列車追跡 folds into View → Train information; the height-cut items have no menu item, the map navigation height-cut button replaces them (P9-D007, P9-03-A04, P9-03-A14)', MENU),
    'docking': ('Docking contents become registry panels with View menu items (P9-D012)', LAYOUT),
    'toolbar-layout': ('Toolbar docking/customizing replaced by the fixed command bar and tool strip (P9-D012)', LAYOUT),
}

M = 'exav-883cf7d-trunk:'
# (pattern over the action id after the source prefix, destination). First match wins;
# a rule that matches nothing fails the check.
RULES = [
    (r'^ui:core/framework/MainWindow\.cs:\d+:mi:Click:handle$', 'special-items'),
    (r'^command:core/framework/MainWindow\.cs:menuQuit$', 'quit'),
    (r'^command:core/framework/MainWindow\.cs:MenuItem_File_(Save|Open)$', 'saves'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_File_New$', 'new-world'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_balanceSheet$', 'balance-sheet'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_RailRoadConstruction|tbRailRoad)$', 'track'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_SlopeRailRoad|tbSlope)$', 'slope'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_Platform|tbStation)$', 'station'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_stationPassageway$', 'passage'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_railStationary|tbRRAcc)$', 'stationary'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_TrainPlacement|tbTrainPlacement)$', 'fleet-place'),
    (r'^command:core/framework/MainWindow\.cs:tbTrainDiagram$', 'fleet-diagram'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_TrainTrading|tbTrainTrading)$', 'fleet-buy'),
    (r'^command:core/framework/MainWindow\.cs:(menuItem_terrain|tbTerrain)$', 'terrain'),
    (r'^command:core/framework/MainWindow\.cs:tbBulldoze$', 'bulldoze'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_land$', 'ground'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_landProperty$', 'land-trading'),
    (r'^command:core/framework/MainWindow\.cs:menuItem_option$', 'options'),
    (r'^command:core/framework/MainWindow\.cs:bar\.Buttons\[index\]$', 'city'),
    (r'^(ui|surface):core/util/command/(CommandExecutor|Command)\.cs:', 'commands'),
    (r'^surface:core/util/command/CommandManager\.cs:', 'command-state'),
    (r'^surface:core/contributions/dock/DockingContribution\.cs:', 'docking'),
    (r'^surface:core/util/(controls/ToolBarCustomizerUI|docking/DockingManagerEx)\.cs:', 'toolbar-layout'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.(menuItem_file|menuItem_File_New|MenuItem_File_Open|MenuItem_File_Save|menuItem[123]|menuQuit) =', 'menu-file'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.menuItem_view =', 'menu-view'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.(menuItem_rail|menuItem_RailRoadConstruction|menuItem_SlopeRailRoad|menuItem_Platform|menuItem_stationPassageway|menuItem_railStationary|menuItem[45]|menuItem_TrainPlacement|menuItem_TrainTrading) =', 'menu-rail'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.(menuItem_road|menuItem_construction|menuItem_terrain) =', 'menu-construction'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.menuItem_config =', 'menu-bar'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbRailRoad =', 'track'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbSlope =', 'slope'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbStation =', 'station'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbRRAcc =', 'stationary'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbTrainPlacement =', 'fleet-place'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbTrainTrading =', 'fleet-buy'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbTrainDiagram =', 'fleet-diagram'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.(tbSeparator|separator) =', 'toolbar-layout'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbTerrain =', 'terrain'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbStruct =', 'city'),
    (r'^surface:core/framework/MainWindow\.cs:control:mi = new MenuItem\(:\d$', 'special-items'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new System\.EventHandler\(this\.onMenuPopup\)', 'menu-popup'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new (SpecialRailPlacementHandler|SpecialStructureHandler)\(contrib\)', 'special-items'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new EventHandler\(handle\):\d$', 'special-items'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new EventHandler\(select\):\d$', 'item-status'),
    (r'^surface:core/framework/MainWindow\.cs:shortcut:this\.menuQuit\.Shortcut', 'shortcut-quit'),
    (r'^surface:core/views/map/MapView\.cs:control:this\.menuItem[14] =', 'map-menu'),
]

# Slice-local adaptations (the source result sits beside each; ECON-POLICY-001).
ADAPTATIONS = [
    {'id': 'P9-03-A01', 'topic': 'Quit and Ctrl+Q',
     'source': 'menuQuit calls Form.Close(); OnClosing asks "ゲームを保存しないで終了しますか？" (Yes/No, default No) once the clock passes three days.',
     'port': 'File → Leave game and Ctrl+Q run the existing Leave game, with its unsaved-draft decision. The shared world keeps running on the server, so leaving loses no game state and the save prompt has nothing to protect (MAN-M01: Exit → participant Leave).'},
    {'id': 'P9-03-A02', 'topic': 'Open and Save',
     'source': 'Two items opening the open-file and save-file dialogs.',
     'port': 'One "Save and restore" item; the panel serves slots, checkpoint, download and upload for both.'},
    {'id': 'P9-03-A03', 'topic': 'Bulldoze menu item',
     'source': 'tbBulldoze has no menu item (P9-02 equivalence).',
     'port': 'Construction → Remove opens the same task, so every toolbar task has a menu equivalent (MAN-A01).'},
    {'id': 'P9-03-A04', 'topic': 'Height-cut window',
     'source': 'View → ハイトカット(&H) submenu and ハイトカットウィンドウ.',
     'port': 'No menu item (owner direction 14 December): the map navigation height-cut button opens a vertical slider (P9-D007, P9-06-A01). The cut steps stay with P9-06.'},
    {'id': 'P9-03-A05', 'topic': 'Menu items open, toolbar buttons toggle',
     'source': 'A controller menu item and its toolbar button run the same Command; ExAV does not toggle a tool off.',
     'port': 'A menu item always opens its task; the tool strip button and letter shortcut keep the port toggle back to Inspect. A fleet page is selected on entry; since P9-03-A14 the other source modes are chosen inside their task.'},
    {'id': 'P9-03-A06', 'topic': 'Plugin menu order',
     'source': 'Set.getOne over an identity Hashtable gives two admissible Rail orders and unordered View/Construction plugin groups (P9-F011).',
     'port': 'Rail: 速度制限 before the separator, 機関庫 before 鉄橋/ガード高架/トンネル (fixture rail-orders admissible[2]). View and Construction plugin groups: the P9-02 fixture listing.'},
    {'id': 'P9-03-A07', 'topic': 'Mnemonics',
     'source': '&-mnemonics with four collisions and 新規作成&(N) (P9-F015).',
     'port': 'No access-key mnemonics: the Game menu has roving arrow/Home/End focus, and browsers reserve Alt+letter. Item labels drop (&X) and the trailing "...".'},
    {'id': 'P9-03-A09', 'topic': 'Four launchers over the seven menus (owner direction 7 December)',
     'source': 'Seven top-level menus: ファイル, 表示, 鉄道, 道路, 工事, 設定, ヘルプ (merge orders 0–6).',
     'port': 'From 1100 px: command-bar launchers Game (File, Settings and Help sections), View, Railway and Construction (Road and Construction sections). '
             'Below 1100 px: one Menu launcher listing the four, each opening with Back. Every source menu keeps its heading, item order and items; '
             'one long menu was too long, and seven launchers needed 1200 px.'},
    {'id': 'P9-03-A10', 'topic': 'Settings section (owner direction 7 December)',
     'source': 'View → 発展パラメータ調整 sits in the View menu; the View panel is a port addition.',
     'port': 'Game → Settings holds Game options, Display, Music & sound and City growth parameters, in that order (owner direction 15 December 2026); View keeps the source order of its remaining items.'},
    {'id': 'P9-03-A11', 'topic': 'Tool strip follows the ExAV toolbar (owner direction 8 December, option C)',
     'source': 'The toolbar holds 線路, 勾配, 駅, 鉄道アクセサリ, the three train buttons, 整地, 建物総合 and 撤去. 鉄橋, ガード高架, トンネル and 機関庫 are Rail items '
               'served by one SpecialPurposeRailController; 信号, 架線柱 and 速度制限 are menu-only plugins; the stadium is a Construction item.',
     'port': 'Twelve strip buttons (from 19): Inspect, Trains, Track, Road, Slope, Special rails, Station, Land, City buildings, Railway accessories, Terrain and Remove. '
             'Special rails opens the special rail last chosen in the catalog and is pressed for all four; City buildings is pressed for the stadium. '
             'Signals, poles and speed limits have no button. Every task keeps its catalog cards and letter shortcut, which open that exact task, and a menu item '
             '(the stadium\'s is City buildings since P9-03-A14).'},
    {'id': 'P9-03-A12', 'topic': 'Three train buttons (owner direction 8 December)',
     'source': 'The toolbar holds 車両設置, 車両売買 and ダイアグラム設定 (tbTrainPlacement, tbTrainTrading, tbTrainDiagram), sharing the commands of '
               'Rail → 車両配置 and 車両購入 and the diagram contribution {CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}.',
     'port': 'One Trains button becomes three joined buttons after Inspect, in toolbar order and named by the source tooltips (Train placement, Train trading, '
             'Diagram settings). Each opens the Trains panel on the page its menu item opens (Owned trains, Buy trains, Controller manager) and is pressed '
             'while that page is open; the pressed one closes the panel. Fourteen strip buttons in all.'},
    {'id': 'P9-03-A13', 'topic': 'Tool strip icons traced from the source bitmaps (owner direction 8 December)',
     'source': 'Toolbar.bmp holds ten 16×15 4-bit icons keyed on #C0C0C0 (toolBarIcons.TransparentColor = GetPixel(0,0)).',
     'port': 'Inline vector traces on the 16×15 grid (ToolIcon.svelte): black as currentColor, the source grey at half opacity, pixel staircases as diagonals and '
             'curves. Inspect (pointing hand), Road (two lanes and a dashed centre line) and Land (a spruce) have no source icon and are drawn on the same grid. '
             'Special rails keeps the port line icon.'},
    {'id': 'P9-03-A14', 'topic': 'Redundant menu items fold (owner direction 9 December)',
     'source': 'Separate items for one destination: 跨線橋 (Stations footbridge page); the three 速度制限 items; Road アクセサリ and 自動車 (empty '
               'bundled pickers); 地表 and 土地売買; 半ボクセル建築 and サッカースタジアム; 整地, 地形操作（範囲指定） and 雛壇と切り通し; '
               '列車情報 and the map window\'s 列車追跡; View → 架線柱を非表示, 試験列車の色設定 and the height-cut items; '
               'マップ (another map window); File → プラグイン一覧.',
     'port': 'One item per destination, carrying every source item, opening the task or panel as it is, where its modes are chosen: Railway → '
             'Stations, Speed limits; Construction → Road construction, City buildings (with the stadium), Modify terrain, Land and ground cover. '
             'View → Train information opens a Train information panel (selector, live details, Move and Follow train) in place of the View '
             'panel section. Pole display and height cut fold into Game → Settings → View, train colors into Settings. View → Map goes '
             '(one map view per page, P9-D007); Ctrl+M still focuses the map. Installed plugins sits under Help.'},
    {'id': 'P9-03-A08', 'topic': 'Bank and securities icons (P9-D018)',
     'source': 'bank_icon.bmp (32×32) and SEC_icon.bmp (64×16) are embedded but never loaded (P9-F012).',
     'port': 'Shown after the labels of View → Bank counter (24×24 CSS from 32×32) and View → Stock market (64×16, native) as decorative images (alt=""), so every label keeps one start edge. The owner approved the look on 16 December 2026 (P9-D018, OWNER-MENU-ICONS-2026-12-16, P9-19).'},
]

# Rows the step closes or narrows. Remaining work stays with its named step.
ROWS = {
    'MAN-A01': ('closed', [], 'Every in-scope toolbar task opens the same task and options from the Game menu; EN/JA desktop, narrow, touch and Observer.'),
    'MAN-E01': ('partial', ['P9-04', 'P9-05'], 'Task groups reachable from tool strip and menu; clock speeds (P9-04) and appearance modes (P9-05) remain.'),
    'MAN-M01': ('partial', ['P9-13'], 'New, Open/Save and Exit → Leave game; installed-plugin list remains with P9-13, MRU with P10.'),
    'MAN-M02': ('partial', ['P9-06', 'P9-07'], 'Every View capability has a menu item; Map focuses the map (Ctrl+M). Height-cut steps (P9-06) and tracking/minimap (P9-07) remain.'),
    'MAN-M03': ('closed', [], 'Every Railway item, including footbridge, speed-limit sections, placement, purchase and timetables.'),
    'MAN-M04': ('closed', [], 'Road group: road construction with its styles; accessory/car items open the same task (P7-24 disposition).'),
    'MAN-M05': ('closed', [], 'Construction group: buildings, terrain scopes, ground cover, land trading, half-voxel, stadium.'),
    'MAN-O01': ('partial', ['P9-04'], 'Task shortcut roles kept; the pause/speed split is P9-04.'),
    'MAN-O02': ('closed', [], 'File → New world reaches both creation routes in the New world panel.'),
    'MAN-O03': ('partial', ['P9-07'], 'Balance sheet and the View reports reachable; tracking remains with P9-07. Video/debug stay excluded.'),
    'MAN-T01': ('partial', ['P9-04'], 'Time stays in the command bar; source speed choices are P9-04.'),
    'DEV-P08': ('closed', [], 'Every in-scope code menu contribution (mergeMenu) traced to a registry destination in menuGroups.'),
}

# The P9-02 fixture source names behind each production menu source id.
STATIC = {'menuItem_File_New', 'MenuItem_File_Open', 'MenuItem_File_Save', 'menuQuit', 'MenuItem_OpenMap',
          'menuItem_balanceSheet', 'menuItem_RailRoadConstruction', 'menuItem_SlopeRailRoad', 'menuItem_Platform',
          'menuItem_stationPassageway', 'menuItem_railStationary', 'menuItem_TrainPlacement', 'menuItem_TrainTrading',
          'menuItem_terrain', 'menuItem_land', 'menuItem_landProperty', 'menuItem_option', 'menuItem_onlineHelp'}
MAP_WINDOW = {'menuItem_heightCut', 'menuItem_heightCutWnd', 'menuItem_trainTracking'}
SPEED = 'plugins/SpeedLimit/MenuContributionImpl.cs'
POLE = 'plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs'
ROAD = 'core/framework/MainWindow.cs#road'

# Menu sources in production order per group (mirrors web/src/lib/game-ui.ts; the Deno
# test fails if they differ). port:* entries have no source menu item.
MENU_ORDER = {
    'file': ['menuItem_File_New', 'MenuItem_File_Open', 'MenuItem_File_Save', 'menuQuit'],
    'view': ['menuItem_balanceSheet', '{12DB2C30-14B2-426D-B324-639BE17268C5}',
             '{7A5AE360-0974-4e6a-A7BB-70A3906C406E}', '{533F5EF1-2E97-46aa-A231-49BB0D2A724D}', 'menuItem_trainTracking',
             '{25FBD928-C82D-4EB3-C477-D08AC8A5504F}', '{8254AA45-A93B-4989-C477-3D3BD31F7A8D}',
             '{C7E08038-DADA-46FD-C477-AEB5A4112B1C}', '{6DC3BD54-6282-4522-A157-C4E15FFF21CE}',
             'core/world/development/LandValueInspectorPlugin.cs', 'plugins/jp.co.tripod.chiname.financial.stockmarket/StockMarketPlugIn.cs',
             'plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs'],
    'rail': ['menuItem_RailRoadConstruction', 'menuItem_SlopeRailRoad', 'menuItem_Platform', 'menuItem_stationPassageway',
             'menuItem_railStationary', 'plugins/org.kohsuke.freetrain.rail.signal/src/MenuContributionImpl.cs',
             SPEED + '#0', SPEED + '#1', SPEED + '#2', 'menuItem_TrainPlacement', 'menuItem_TrainTrading',
             '{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}', POLE, 'plugins/org.kohsuke.freetrain.rail.garage/src/TrainGarage.cs',
             'core/world/rail/BridgeRail.cs', 'core/world/rail/StealSupportedRailContributionImpl.cs', 'core/world/rail/TunnelRail.cs'],
    'road': [ROAD, 'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs',
             'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs'],
    'construction': ['plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs',
                     'plugins/jp.co.tripod.chiname.lib.halfvoxel/MenuContributionImpl.cs',
                     'plugins/org.kohsuke.freetrain.soccerStadium/src/ContributionImpl.cs', 'menuItem_terrain',
                     'plugins/foobarbazer.Mountain2/src/Mountain2Contribution.cs',
                     'plugins/org.kohsuke.freetrain.terrain.terrace/src/TerraceContributionImpl.cs', 'menuItem_land',
                     'menuItem_landProperty', 'port:bulldoze'],
    # Owner direction 15 December 2026: 音楽 (BGM) and the 効果音 submenu with its あり/なし pair (P9-09) are one
    # item opening the Music & sound panel.
    # Owner direction 15 December 2026: Game options, Display, Music & sound, City growth parameters.
    'settings': ['menuItem_option', 'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs', 'port:view', POLE + '#hide',
                 'menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect',
                 'core/world/development/DevelopConfigurePlugin.cs'],
    # Credits and License open from About (in the game and the connect dialog), not from their own items.
    'help': ['menuItem_onlineHelp', 'menuItem_listPlugins', 'menuItem_About', 'port:optional-credits'],
}
# Source items the owner moved to another source menu: source → (source menu, port menu, adaptation).
RELOCATED = {
    'core/world/development/DevelopConfigurePlugin.cs': ('view', 'settings', 'P9-03-A10'),
    'menuItem_listPlugins': ('file', 'help', 'P9-03-A14'),
    'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs': ('view', 'settings', 'P9-03-A14'),
    POLE + '#hide': ('view', 'settings', 'P9-03-A14'),
}
# P9-03-A14 (owner direction 9 December): source items folded into the item of the
# source listed first, which opens the same task or panel and offers their modes.
# Folded sources follow their lead in MENU_ORDER and are left out of the order checks.
FOLDED = {
    'menuItem_trainTracking': '{533F5EF1-2E97-46aa-A231-49BB0D2A724D}',
    'menuItem_stationPassageway': 'menuItem_Platform',
    SPEED + '#1': SPEED + '#0', SPEED + '#2': SPEED + '#0',
    'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs': ROAD,
    'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs': ROAD,
    'plugins/jp.co.tripod.chiname.lib.halfvoxel/MenuContributionImpl.cs': 'plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs',
    'plugins/org.kohsuke.freetrain.soccerStadium/src/ContributionImpl.cs': 'plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs',
    'plugins/foobarbazer.Mountain2/src/Mountain2Contribution.cs': 'menuItem_terrain',
    'plugins/org.kohsuke.freetrain.terrain.terrace/src/TerraceContributionImpl.cs': 'menuItem_terrain',
    'menuItem_landProperty': 'menuItem_land',
    'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs': 'menuItem_option',
    POLE + '#hide': 'port:view',
}
# Source menu items with no item in the port menu, and where they go.
NOT_SHOWN = {
    'mruMenuItem': 'P10 recent files',
    'MenuItem_OpenMap': 'one map view per page (P9-D007); Ctrl+M focuses it (P9-03-A14)',
    # Owner direction 14 December: the map navigation's height-cut button and its slider replace both items.
    'menuItem_heightCut': 'the map navigation height-cut button and its vertical slider (P9-03-A04, P9-06-A01)',
    'menuItem_heightCutWnd': 'the map navigation height-cut button and its vertical slider (P9-03-A04, P9-06-A01)',
}
# Source toolbar buttons → port tool strip button (MAN-A01 equivalence).
TOOLBAR = {
    'tbTimer': ('command bar Time toggle and speed drop-down (P9-04)', None),
    'tbRailRoad': ('build', 'menuItem_RailRoadConstruction'),
    'tbSlope': ('slope', 'menuItem_SlopeRailRoad'),
    'tbStation': ('station', 'menuItem_Platform'),
    'tbRRAcc': ('stationary', 'menuItem_railStationary'),
    'tbTrainPlacement': ('fleet', 'menuItem_TrainPlacement'),
    'tbTrainTrading': ('fleet', 'menuItem_TrainTrading'),
    'tbTrainDiagram': ('fleet', '{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}'),
    'tbTerrain': ('terrain', 'menuItem_terrain'),
    'tbStruct': ('city', 'plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs'),
    'tbBulldoze': ('remove', 'port:bulldoze'),
    'viewDayAndNight': ('game time day/night sub-panel and View panel appearance (P9-05-A07)', None),
    'viewAlwaysDay': ('game time day/night sub-panel and View panel appearance (P9-05-A07)', None),
    'viewAlwaysNight': ('game time day/night sub-panel and View panel appearance (P9-05-A07)', None),
}
TEXTS = ('Designer and plugin-loader literals (XML element names, executor registration, docking menu '
         'captions) with no player-visible wording. The browser registry labels replace them; '
         'P9-15 classifies the candidates.')


# ---- P9-04: clock speeds and fast mode -------------------------------------------------
SV = 'src/FreeTrain.Online.Session/SessionHost.cs'
CLOCK_UI = [UI + 'lib/clock.ts', UI + 'lib/game-time.ts', UI + 'App.svelte', UI + 'style.css', UT + 'clock.test.ts', BR + 'clock.spec.ts', CLOCK_DOC]
CLOCK_SHARED = CLOCK_UI + [SV, 'tests/FreeTrain.Online.Tests/PlaybackRateTests.cs', 'prototype/protocol/schema.json']
CLOCK_PUMP = [SV, 'src/FreeTrain.Online.Server/NetworkSession.cs', 'tests/FreeTrain.Online.Tests/PlaybackRateTests.cs',
              'tools/TerrainTransportProbe/ClockRates.cs', CLOCK_RESULTS, BR + 'game-toolbar.spec.ts', CLOCK_DOC]
CLOCK_DESTINATIONS = {
    'clock-toggle': ('Time button (tbTimer, toggleClock): the command-bar Pause/Run toggle sends the confirmed pause or run', CLOCK_SHARED),
    'clock-toggle-state': ('updateClock (tbTimer.Pushed while stopped): the toggle shows ▶ Run while paused, Ⅱ Pause while running', CLOCK_UI),
    'clock-menu': ('Clock drop-down: the speed launcher opens 一時停止, the viewing presets, ゆっくり, 普通, 高速 and 最高速', CLOCK_UI),
    'clock-stop': ('一時停止 → confirmed pause; the rate is kept (P9-F006 corrected)', CLOCK_SHARED),
    'clock-speed': ('ゆっくり/普通/高速/最高速 → Owner-only setPlaybackRate 0.5/1/2/8, then run if paused (timer.Start())', CLOCK_SHARED),
    'clock-checked': ('clockMenuUpdater: exactly one item pressed, 一時停止 while paused, else the confirmed rate', CLOCK_UI),
    'shared-pump': ('timerHandler: SessionHost.PumpRealtime on the 50 ms server pump; Fastest within FastestPumpBudget (P9-04-A01)', CLOCK_PUMP),
    'status-clock': ('statusBar_Time / updateDisplayedCurrentTime: the command-bar game time, JA Time.displayString', CLOCK_UI),
}
CLOCK_RULES = [
    (r'^ui:core/framework/MainWindow\.cs:\d+:this\.menuItem_ClockStop:Click:', 'clock-stop'),
    (r'^ui:core/framework/MainWindow\.cs:\d+:this\.menuItem_ClockGo[1-4]:Click:', 'clock-speed'),
    (r'^command:core/framework/MainWindow\.cs:tbTimer$', 'clock-toggle'),
    (r'^command:core/framework/MainWindow\.cs:statusBar_Time$', 'status-clock'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.tbTimer =', 'clock-toggle'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.menuItem_Clock(Stop|Go[1-4]) =', 'clock-menu'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new EventHandler\(timerHandler\):[12]$', 'shared-pump'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new EventHandler\(clockMenuUpdater\):1$', 'clock-checked'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new CommandHandler\(toggleClock\):1$', 'clock-toggle'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new CommandHandler\(updateClock\):1$', 'clock-toggle-state'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new CommandHandler\(updateDisplayedCurrentTime\):1$', 'status-clock'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new System\.EventHandler\(this\.menuItem_ClockStop_Click\):1$', 'clock-stop'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new System\.EventHandler\(this\.menuItem_ClockGo[1-4]_Click\):1$', 'clock-speed'),
]
# Production clock drop-down (mirrors web/src/lib/clock.ts; the Deno test compares them).
# Source items carry their P9-02 port rate; port:* items are the STRETCH-SMOOTH-TRAINS presets.
CLOCK_MENU = [
    ('menuItem_ClockStop', None, 'pause'),
    ('port:viewing-slowest', 0.125, 'gameSpeedSlowest'),
    ('port:viewing-slower', 0.25, 'gameSpeedSlower'),
    ('menuItem_ClockGo1', 0.5, 'gameSpeedSlow'),
    ('menuItem_ClockGo2', 1, 'gameSpeedNormal'),
    ('menuItem_ClockGo3', 2, 'gameSpeedFast'),
    ('menuItem_ClockGo4', 8, 'gameSpeedFastest'),
]
FASTEST = 8
CLOCK_ADAPTATIONS = [
    {'id': 'P9-04-A01', 'topic': 'Fastest (P9-D004)',
     'source': 'menuItem_ClockGo4 sets a 1 ms interval; timerHandler loops two minutes per iteration while the window can focus, bound only by the CPU (single player).',
     'port': 'A fixed, Owner-only 8× preset on the shared clock. A pump catches up at most 16 minutes (100 ms of nominal time) and, after its first minute, '
             'stops once it has spent FastestPumpBudget (30 ms), dropping the rest of the allowance. Commands, leases and publication keep their 50 ms service; '
             'a world whose minutes cost more runs below 8×. Slower rates keep their pacing. The empirical gate is recorded in clock-rate-results.json.'},
    {'id': 'P9-04-A02', 'topic': 'No local pause (P9-F003)',
     'source': 'The timer only ticks while the window can focus (modal dialogs) and Clock.tick returns while a construction controller is active.',
     'port': 'Shared time never pauses for focus, dialogs, panels or tools; only a confirmed pause stops it (fixtures fast-focus-lost, fast-controller-active, timer-modal).'},
    {'id': 'P9-04-A03', 'topic': 'Roles',
     'source': 'Single player: anyone at the keyboard chooses any speed.',
     'port': 'Rates are Owner-only (P9-D004). An Operator may pause, and resume at the confirmed rate (一時停止 and the checked speed); an Observer changes nothing.'},
    {'id': 'P9-04-A04', 'topic': 'Viewing presets',
     'source': 'Four speeds and 一時停止.',
     'port': 'The STRETCH-SMOOTH-TRAINS presets 0.125× and 0.25× sit between 一時停止 and ゆっくり, by rate. Trains animate at 1× and below; Fast and Fastest draw committed poses.'},
    {'id': 'P9-04-A05', 'topic': 'Resume after 一時停止 (P9-F006)',
     'source': 'menuItem_ClockStop sets the 9,999 ms sentinel, so the toolbar Time button resumes at about 0.01× with no item checked.',
     'port': 'The confirmed rate is kept across pause and resume; the toggle resumes at it and its item is checked again.'},
    {'id': 'P9-04-A06', 'topic': 'Status refresh (P9-F002)',
     'source': 'In fast mode the status clock refreshes when (i%60*24)==0, every 60 iterations; otherwise on the 500 ms status timer.',
     'port': 'The status clock shows the confirmed minute of every publication (5 Hz in mixed worlds, 10 Hz otherwise) at every rate.'},
    {'id': 'P9-04-A07', 'topic': 'Rate is session state',
     'source': 'The timer is window state: OnLoad starts it at the 100 ms default (Normal); File → Open keeps the running interval.',
     'port': 'The rate is never saved. A world replacement, creation or server restart starts at Normal, so every participant sees the same reset; reconnects keep the rate.'},
    {'id': 'P9-04-A08', 'topic': 'Step',
     'source': 'No single-minute step.',
     'port': 'The port Step button stays beside the Time controls (MAN-T01: "existing Step remains available").'},
]
CLOCK_ROWS = {
    'MAN-E01': ('partial', ['P9-05'], 'Clock speeds: the Time toggle and drop-down with the source speeds; appearance modes remain with P9-05.'),
    'MAN-E16': ('partial', ['P9-HELP'], 'Clock speeds change only the shared rate (0.5×/1×/2×/8× of the 50 ms minute); train speeds, calendar and economy are unchanged. '
                                       'Prototype 3 time scales stay excluded. The help wording remains with P9-HELP.'),
    'MAN-O01': ('closed', [], 'The pause/speed split: the Time button toggles and its ▾ chooses the speed, as in the newer wiki toolbar.'),
    'MAN-T01': ('closed', [], 'Click to pause or resume; the adjacent ▾ chooses 一時停止/ゆっくり/普通/高速/最高速; Step remains.'),
}
# Fastest gate (P9-D004) over the recorded measurements. Committed and integrated worlds must
# hold 8× within pacing slack with commands serviced every pump; heavier capacity worlds are
# recorded, and the budget must keep their service interval no worse than the unbudgeted run.
GATE = {'achievedShare': 0.95, 'servicePumpP95Ms': 60, 'pumpP95Ms': 30}
CAPACITY_WORLDS = {'world.json'}


def clock_gate(results):
    runs = results['results']
    if results.get('fastestBudgetMs') != 30:
        raise ValueError('Recorded measurements use another Fastest budget')
    verdicts = []
    for world in dict.fromkeys(r['world'] for r in runs):
        mine = [r for r in runs if r['world'] == world]
        fast = next((r for r in mine if r['rate'] == FASTEST and r['budget']), None)
        if fast is None or not any(r['rate'] == 1 for r in mine):
            raise ValueError('Missing Fastest or Normal measurement for ' + world)
        held = (fast['achievedShare'] >= GATE['achievedShare'] and fast['serviceIntervalMs']['p95'] <= GATE['servicePumpP95Ms']
                and fast['pumpMs']['p95'] <= GATE['pumpP95Ms'])
        if world in CAPACITY_WORLDS:
            free = next((r for r in mine if r['rate'] == FASTEST and not r['budget']), None)
            if free is None or fast['serviceIntervalMs']['p95'] > free['serviceIntervalMs']['p95']:
                raise ValueError('The Fastest budget does not bound service on ' + world)
            verdict = 'capacity (P11): below 8×, service bounded by the budget'
        elif not held:
            raise ValueError(f'Fastest gate fails on {world}: {fast["achievedShare"]}')
        else:
            verdict = '8× held'
        verdicts.append({'world': world, 'saveSha256': fast['saveSha256'], 'achievedRate': fast['achievedRate'],
                         'achievedShare': fast['achievedShare'], 'pumpP95Ms': fast['pumpMs']['p95'],
                         'serviceP95Ms': fast['serviceIntervalMs']['p95'], 'deltaBytesPerSecond': fast['deltaBytes']['perSecond'],
                         'verdict': verdict})
    return verdicts


def build_clock(review, fixtures):
    cases = {c['id']: c for c in fixtures['groups']['clockMenu']['cases']}
    for source, rate, _ in CLOCK_MENU:
        if not source.startswith('menuItem_ClockGo'):
            continue
        case = next(c for c in cases.values() if c['input']['actions'][-1] == source)
        expected = (case['expected'].get('adapted') or {}).get('rate') or case['expected']['source']['portRateEquivalent']
        n, _, d = str(expected).partition('/')
        if float(n) / float(d or 1) != rate:
            raise ValueError(f'{source} rate differs from the P9-02 fixture: {rate}')
    rates = [r for _, r, _ in CLOCK_MENU if r is not None]
    if rates != sorted(rates) or rates[-1] != FASTEST:
        raise ValueError('Clock drop-down rates out of order')
    compiled = [(re.compile(p), d) for p, d in CLOCK_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action['disposition'] != 'p9-residue' or action.get('step') != 'P9-04':
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-04 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': CLOCK_DESTINATIONS[match[1]][0]})
    unused = [CLOCK_RULES[i][0] for i in range(len(CLOCK_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-04']
    if len(actions) != step['residueActions']:
        raise ValueError(f'P9-04 denominators changed: {len(actions)}')
    if sorted(CLOCK_ROWS) != sorted(step['rows']):
        raise ValueError('P9-04 rows differ from the review')
    for binding, (_, witnesses) in CLOCK_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    results = read(CLOCK_RESULTS)
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-07',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Time toggle and drop-down bound to the shared clock; Fastest 8× (P9-D004) with a 30 ms pump budget; protocol 18 (rate 8), Save 14 unchanged.',
        'counts': {'residue': len(actions), 'rows': len(CLOCK_ROWS), 'clockItems': len(CLOCK_MENU)},
        'decisions': step['decisions'],
        'protocol': {'version': 18, 'change': 'PlaybackRate admits 8 (Fastest); protocol 17 clients receive HTTP 426. Save 14 unchanged: the rate is session state.'},
        'adaptations': CLOCK_ADAPTATIONS,
        'clockMenu': [{'source': s, 'rate': r, 'labelKey': k,
                       'fixtureCases': sorted(c for c, v in cases.items() if v['input']['actions'][-1] == s)} for s, r, k in CLOCK_MENU],
        'fastestGate': {'criteria': GATE, 'measurements': CLOCK_RESULTS, 'worlds': clock_gate(results)},
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in CLOCK_ROWS.items()],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in CLOCK_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-05: appearance modes ----------------------------------------------------------
APPEARANCE_UI = [UI + 'lib/appearance.ts', UI + 'MapView.svelte', UI + 'App.svelte', UI + 'ToolIcon.svelte', UI + 'lib/map-renderer.ts', UI + 'lib/game-ui.ts',
                 UT + 'appearance.test.ts', BR + 'appearance.spec.ts', APPEARANCE_DOC]
APPEARANCE_PREVIEW = [UI + 'lib/shown-appearance.svelte.ts', UI + 'CatalogPreview.svelte', UI + 'FormationPreview.svelte',
                      UI + 'lib/catalog-preview.ts', BR + 'appearance.spec.ts', APPEARANCE_DOC]
APPEARANCE_DESTINATIONS = {
    'day-night-choice': ('viewDayAndNight/viewAlwaysDay/viewAlwaysNight → View panel "Day and night" choice: Follow clock / Always day / Always night '
                         '(registry day-night, local, all roles; P9-05-A03) and the game time\'s day/night sub-panel (P9-05-A07)', APPEARANCE_UI),
    'day-night-changed': ('viewOptionDayNightChanged → the choice is stored per browser and the map redraws at once (P9-05-A01)', APPEARANCE_UI),
    'day-night-update': ('viewOptionDayNightUpdate (tbb.Pushed) → the select and the pressed sub-panel button show the stored choice; one choice at a time', APPEARANCE_UI),
    'preview-redraw': ('OnViewOptionChanged → updatePreview: catalog and formation previews redraw with the shown appearance', APPEARANCE_PREVIEW),
}
APPEARANCE_RULES = [
    (r'^command:core/framework/MainWindow\.cs:view(DayAndNight|AlwaysDay|AlwaysNight)$', 'day-night-choice'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.view(DayAndNight|AlwaysDay|AlwaysNight) =', 'day-night-choice'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new CommandHandler\(viewOptionDayNightChanged\):[123]$', 'day-night-changed'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new CommandHandler\(viewOptionDayNightUpdate\):[123]$', 'day-night-update'),
    (r'^surface:core/controllers/(AbstractControllerForm|ControllerHostForm)\.cs:delegate:new OptionChangedHandler\(updatePreview\):[12]$', 'preview-redraw'),
]
# Production choices (mirror web/src/lib/appearance.ts; web/tests/appearance.test.ts compares them),
# with the source NightSpriteMode each day/night choice ports (fixture appearanceState modes).
DAY_NIGHT = [('followClock', 'AlignClock', 'dayNightFollowClock'), ('alwaysDay', 'AlwaysDay', 'dayNightAlwaysDay'),
             ('alwaysNight', 'AlwaysNight', 'dayNightAlwaysNight')]
SEASONS = [('followCalendar', None, 'seasonFollowCalendar'), ('spring', 'Spring', 'seasonSpring'), ('summer', 'Summer', 'seasonSummer'),
           ('autumn', 'Autumn', 'seasonAutumn'), ('winter', 'Winter', 'seasonWinter')]
APPEARANCE_ADAPTATIONS = [
    {'id': 'P9-05-A01', 'topic': 'Local, not saved (P9-D003, OWNER-APPEARANCE-2026-12-06)',
     'source': 'GlobalViewOptions.nightSpriteMode is a [Serializable] field of World, saved with the game and shared by everyone viewing it.',
     'port': 'Each browser keeps its own choice in localStorage (freetrain-online.appearance.v1). Every role may change it; it never reaches the server, '
             'a save or another player. A missing, invalid or unreadable value falls back to Follow, field by field. Save 14 and protocol 18 are unchanged.'},
    {'id': 'P9-05-A02', 'topic': 'Season override (port addition, P9-D003)',
     'source': 'No in-game season choice: the season is always Time.season.',
     'port': 'A Season choice beside Day and night: Follow calendar (default) or Always spring/summer/autumn/winter. It replaces the old Winter switch.'},
    {'id': 'P9-05-A03', 'topic': 'Toolbar buttons become View panel choices',
     'source': 'Three toolbar toggle buttons (昼と夜, 常に昼, 常に夜) with one pushed (viewOptionDayNightUpdate); no menu item.',
     'port': 'Two labelled selects in the View panel (P9-03 maps the buttons there), keyboard and touch operable at narrow widths. JA option labels are the source tooltips.'},
    {'id': 'P9-05-A04', 'topic': 'Whole-map repaint (P9-D016, P9-F016)',
     'source': 'Pictures load lazily, so a picture first drawn between midnight and 06:00 of a new season loads the new art at once while loaded pictures keep the old art until 06:00.',
     'port': 'The whole map switches together at the repaint: Follow calendar keeps the previous season until 06:00 of the first day. Joining, a reload, a new or '
             'replaced world and any appearance choice repaint at once with the calendar season (World.onNewWorld, nightSpriteMode setter).'},
    {'id': 'P9-05-A05', 'topic': 'Repaint at any rate',
     'source': 'Clock.tick repaints on the exact 06:00/18:00 minute; every minute is ticked.',
     'port': 'Publications may skip minutes at Fast and Fastest, so a repaint is any change of the 12-hour window that starts at 06:00 or 18:00. The season is read '
             'at that window\'s own 06:00/18:00 minute, so a skipped minute never changes the result. Day/night is the clock hour of the shown minute.'},
    {'id': 'P9-05-A06', 'topic': 'Previews outside a live world',
     'source': 'Controller previews exist only in a running world.',
     'port': 'Before joining, and in the demo scene, the map and previews use spring day. The train colour test keeps its explicit day and night pair (P5-25).'},
    {'id': 'P9-05-A07', 'topic': 'Day/night buttons under the game time (owner direction 8 December)',
     'source': 'toolBar2, a second toolbar row, holds the three toggle buttons with DayNight.bmp icons; one is pushed.',
     'port': 'The game time in the command bar is a button showing the current choice\'s icon. It slides out a sub-panel with the three buttons (traced DayNight.bmp '
             'icons, source tooltips as labels), one pressed; it stays open to show the choice and closes like the speed drop-down. It shares the stored choice '
             'with the View panel select. Below 760 px, where the game time is hidden, the View panel select remains.'},
]
APPEARANCE_ROWS = {
    'MAN-E01': ('closed', [], 'Task groups (P9-03), clock speeds (P9-04) and the automatic/day/night appearance modes: Follow clock switches at exactly 06:00/18:00 '
                              'and is a separate control from clock and train speed.'),
    'MAN-O12': ('partial', ['P9-15'], 'Automatic day/night versus Always day/Always night are explicit local choices that follow the source clock; '
                                      'the glossary wording remains with P9-15 and the manual with P9-HELP.'),
    'MAN-A20': ('partial', ['P9-12'], 'Appearance modes are accounted for through their source consumers (MainWindow toolbar commands, GlobalViewOptions, '
                                      'updatePreview) with P9-05-A01–A07; the remaining MAN-A20 items stay with P9-12.'),
    'DEV-A04': ('closed', [], 'Month and 06:00/18:00 boundaries and forced appearance run in production against every P9-02 appearance case; the eight-appearance '
                              'pixel and pick galleries of the P2–P7 rendering slices (city, station, railway) re-run with the new controls.'),
}
APPEARANCE_TEXTS = 'Designer form names (this.Name = "AbstractControllerImpl"/"AbstractControllerForm") with no player-visible wording; P9-15 classifies them.'


def build_appearance(review, fixtures):
    state, switch = fixtures['groups']['appearanceState'], fixtures['groups']['appearanceSwitch']
    modes = {c['input']['mode'] for c in state['cases'] + switch['cases'] if 'mode' in c['input']}
    modes |= {ch['mode'] for c in switch['cases'] for ch in c['input'].get('changes', [])}
    if modes != {source for _, source, _ in DAY_NIGHT}:
        raise ValueError('Day/night choices do not cover the fixture NightSpriteMode values: ' + ', '.join(sorted(modes)))
    seasons = next(c for c in state['cases'] if c['id'] == 'season-months')['expected']['source']['seasons']
    if sorted(set(seasons)) != sorted(source for _, source, _ in SEASONS if source):
        raise ValueError('Season choices do not cover the fixture seasons')
    planned = [c for c in state['cases'] + switch['cases'] if c['classification'] == 'plan-adaptation']
    if any('P9-D003' not in c.get('decisions', []) for c in planned):
        raise ValueError('An appearance plan adaptation is not P9-D003')
    compiled = [(re.compile(p), d) for p, d in APPEARANCE_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-05' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-05 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': APPEARANCE_DESTINATIONS[match[1]][0]})
    unused = [APPEARANCE_RULES[i][0] for i in range(len(APPEARANCE_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-05']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step['closureActions']}:
        raise ValueError(f'P9-05 denominators changed: {counts}')
    if sorted(APPEARANCE_ROWS) != sorted(step['rows']):
        raise ValueError('P9-05 rows differ from the review')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-05']
    if sum(t['count'] for t in texts) != step['consumerTexts']:
        raise ValueError('P9-05 consumer texts changed')
    for binding, (_, witnesses) in APPEARANCE_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-07',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'View panel Day and night and Season choices, local per browser; Follow switches at the P9-02 repaint minutes; previews redraw; '
                         'no simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(APPEARANCE_ROWS), 'consumerTexts': step['consumerTexts'],
                   'fixtureCases': len(state['cases']) + len(switch['cases'])},
        'decisions': step['decisions'],
        'storage': {'key': 'freetrain-online.appearance.v1', 'fallback': {'dayNight': 'followClock', 'season': 'followCalendar'}},
        'choices': {'dayNight': [c for c, _, _ in DAY_NIGHT], 'season': [c for c, _, _ in SEASONS]},
        'choiceSources': [{'choice': c, 'source': src, 'labelKey': k} for c, src, k in DAY_NIGHT + SEASONS],
        'fixtures': {'appearanceState': [c['id'] for c in state['cases']], 'appearanceSwitch': [c['id'] for c in switch['cases']]},
        'adaptations': APPEARANCE_ADAPTATIONS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in APPEARANCE_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': APPEARANCE_TEXTS, 'step': t['step']} for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in APPEARANCE_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-06: map view options ----------------------------------------------------------
MAP_VIEW_CORE = [UI + 'lib/map-view-options.ts', UI + 'MapView.svelte', UT + 'map-view-options.test.ts', BR + 'map-view-options.spec.ts', MAP_VIEW_DOC]
MAP_VIEW_DESTINATIONS = {
    'cut-slider': ('HeightCutWindow TrackBar → the map navigation height-cut button\'s vertical slider, 0..levels-1, labelled なし/地表/±n '
                   '(aria-valuetext) and kept in step with every other cut change (P9-D007, P9-06-A01)', MAP_VIEW_CORE),
    'cut-menu': ('View → 高さカット / 高さカットウィンドウ and the checked level submenu → the map navigation height-cut button, which shows '
                 'the raw level and opens the vertical slider; no menu item (P9-03-A04, P9-06-A01)',
                 MAP_VIEW_CORE + [UI + 'lib/game-ui.ts']),
    'cut-wheel': ('OnMouseWheel → Shift+wheel steps the cut one level per event (DOM deltaY>0 raises), Alt/Option with - / + / = steps it '
                  'from the keyboard; the plain wheel and keys keep zoom and pan (P9-D008, P9-06-A02)', MAP_VIEW_CORE + [UI + 'lib/map-input.ts']),
    'drag-pan': ('OnMouseDown/Move/Up/OnClick → drag pan for every button and tool beyond 5 px, Ctrl and Shift ×2 sampled at the press, '
                 'a release within 5 px still clicking; P9-F008 corrected (P9-06-A03–A05)', MAP_VIEW_CORE),
    'hide-trees': ('ConfigDialog hideTrees → the View panel "Show trees" switch, inverted and on by default (registry hide-trees, local): unchecked, '
                   'MountainVoxel tree sprites are not drawn or picked; ground stays (P9-D009, P9-06-A06/A08)',
                   MAP_VIEW_CORE + [UI + 'lib/terrain-renderer.ts', UI + 'lib/map-renderer.ts', UI + 'lib/game-ui.ts']),
    'bounding-boxes': ('ConfigDialog showBoundingBox (描画範囲を表示(デバッグ)) → not ported (owner direction 14 December): no View switch, '
                       'no outline; a stored boundingBoxes field from earlier versions is ignored (P9-06-A07)',
                       [UI + 'lib/map-view-options.ts', UT + 'map-view-options.test.ts', BR + 'map-view-options.spec.ts', MAP_VIEW_DOC]),
}
MAP_VIEW_RULES = [
    (r'^(ui|surface):core/views/map/HeightCutWindow\.cs:', 'cut-slider'),
    (r'^surface:lib/Controls/src/TrackBarEx\.cs:input-hook:protected override void OnMouseWheel', 'cut-slider'),
    (r'^(ui|surface):core/views/map/MapView\.cs:.*menuItem_heightCut', 'cut-menu'),
    (r'^surface:core/views/map/MapView\.cs:input-hook:protected override void OnMouseWheel', 'cut-wheel'),
    (r'^surface:core/views/map/MapView\.cs:input-hook:protected override void On(MouseDown|MouseMove|MouseUp|Click)\(', 'drag-pan'),
    (r'^surface:core/framework/ConfigDialog\.cs:control:this\.hideTrees =', 'hide-trees'),
    (r'^surface:core/framework/ConfigDialog\.cs:control:this\.showBoundingBox =', 'bounding-boxes'),
]
# Every P9-02 case the slice replays in production (web/tests/map-view-options.test.ts), by group.
MAP_VIEW_FIXTURES = {'heightCut': 20, 'pan': 11}
MAP_VIEW_OPTIONS = {'opt-hide-trees': ('hideTrees', 'hideTrees', 'hide-trees')}
# P9-02 option cases the port no longer delivers (owner direction), by source field.
MAP_VIEW_RETIRED_OPTIONS = {'opt-draw-bounding-box': 'drawBoundingBox'}
MAP_VIEW_ADAPTATIONS = [
    {'id': 'P9-06-A01', 'topic': 'Height-cut window and menu become the map navigation height-cut button (P9-D007)',
     'source': 'A vertical TrackBar in a floating tool window (0..size.z-1) and a View submenu with one checked item per level, labelled なし/地表/h-waterLevel.',
     'port': 'A map navigation button shows the raw level in a drawn circle and opens a vertical range above it with the same range and labels '
             '(aria-valuetext), usable by keyboard and touch at 390 px; there is no menu item or View panel slider (owner direction 14 December). '
             'A polite live region announces every change.'},
    {'id': 'P9-06-A02', 'topic': 'Shift+wheel and Alt/Option step keys (P9-D008, P9-Q007)',
     'source': 'Every plain wheel event steps the cut by one level whatever its delta; modifiers are ignored (P9-F004). There is no keyboard step and no zoom.',
     'port': 'Shift+wheel steps one level per event (deltaX where the browser turns Shift+wheel horizontal); Alt/Option with - lowers and with + or = raises, '
             'by typed character or physical key. The plain wheel and plain - / + / = keep zoom and pan; Ctrl/Cmd stays browser page zoom.'},
    {'id': 'P9-06-A03', 'topic': 'Drag pan in every tool and for every button (MAN-W11)',
     'source': 'OnMouseDown starts a drag for every button in every controller; the release clicks only when the drag did not pan; right clicks go to onRightClick.',
     'port': 'The same rule, replacing the earlier Inspect-only 3 px pan. The context menu is suppressed on the map; a right click without a pan has no action, '
             'because the controllers\' right-click actions were delivered by their slices as explicit controls. Terrain painting keeps the left drag; '
             'one-finger touch pans as the left button.'},
    {'id': 'P9-06-A04', 'topic': 'P9-F008 margin shift corrected',
     'source': 'Every successful drag also moves 16 px left and 8 px up (AutoScrollPosition read, scrollPos setter written).',
     'port': 'The view moves by the pointer distance times the Ctrl/Shift factor only.'},
    {'id': 'P9-06-A05', 'topic': 'No scroll clamp',
     'source': 'AutoScroll keeps the scroll position inside 0..AutoScrollMinSize.',
     'port': 'The camera stays free (P3-05; Reset camera returns), so pan-clamp-high ends at [4000, 805] where the source and the plan clamp to [4000, 800]. '
             'pan-clamp-low needs no clamp and matches.'},
    {'id': 'P9-06-A06', 'topic': 'Local options (P9-D009)',
     'source': 'GlobalOptions.drawBoundingBox and hideTrees are application options saved by the Options dialog, default false.',
     'port': 'hideTrees is a View panel switch for every role, stored per browser in localStorage (freetrain-online.map-view.v1), default off, falling back to off on its own; '
             'never world state, protocol or save. drawBoundingBox is not ported (P9-06-A07).'},
    {'id': 'P9-06-A07', 'topic': 'Drawing range outline not ported (owner direction 14 December)',
     'source': 'QuarterViewDrawer.draw outlines each redrawn region (Inflate(-1,-1), drawBox) in the window-sized offscreen buffer, so a full redraw '
               'frames the window and each scrolled strip or dirty rectangle is outlined; drawBox also fills it white (P9-06-F001). A debug option, default off.',
     'port': 'No option. The port\'s retained terrain buffer is overscanned beyond the view and panning moves it instead of redrawing strips, so full-render '
             'outlines fall off screen and only local repaints would show, while cars, labels and previews are composited over it unoutlined: the '
             'option no longer showed what ExAV\'s did. Removed by owner direction after delivery on 7 December.'},
    {'id': 'P9-06-A08', 'topic': 'Picking with hidden trees',
     'source': 'Clicks pick by location, top-down from the cut, so hiding trees changes no pick.',
     'port': 'Picks follow the visible pixels: with trees hidden no tree is drawn or picked, and every pick equals the same world without trees.'},
]
MAP_VIEW_FINDINGS = [
    {'id': 'P9-06-F001', 'finding': 'DirectDraw.cpp drawBox calls GDI Rectangle on a fresh surface DC, whose default brush is WHITE_BRUSH, so with drawBoundingBox on '
                                    'every redrawn region is filled white over the map it just drew. The intent (描画範囲を表示) is an outline. Until 14 December the '
                                    'port drew the black outline only (obvious defect, ECON-POLICY-001); the option is no longer ported (P9-06-A07).'},
]
MAP_VIEW_ROWS = {
    'MAN-A14': ('closed', [], 'Cut slider and Shift+wheel/Alt keys, the inclusive 0..cut boundary and underground chip (P9-02 draw cases in production), top-down '
                              'picking, tall-building cut silhouettes and picks (P7 city galleries re-run) and the documented pan modifiers with their '
                              'recorded portable dispositions (P9-06-A02–A05).'),
    'MAN-E03': ('partial', ['P9-07', 'P9-12'], 'Pole and height-cut View items are accounted for (the height cut on the map navigation button); train tracking and multiple map windows remain with P9-07, '
                                               'the station list and inspectors with P9-12.'),
    'MAN-M02': ('partial', ['P9-07'], 'Height cut and height-cut window are the map navigation height-cut button and its slider with source labels; train information/tracking stays with P9-07.'),
    'MAN-W11': ('closed', [], 'Left or right drag scrolls beyond 5 px, Shift or Ctrl doubles and both quadruple it; Shift+wheel and the slider change the cut, '
                              'which limits the displayed height inclusively.'),
}
MAP_VIEW_TEXTS = ('Height-cut labels なし/地表 are now the locale keys heightCutNone/heightCutSurface; the menu captions, designer form names, '
                  'Debug.WriteLine strings and the source-only PreviewForm/PreviewMapWindow names carry no new player-visible wording. P9-15 classifies them.')


def build_map_view(review, fixtures):
    groups = fixtures['groups']
    for name, count in MAP_VIEW_FIXTURES.items():
        if len(groups[name]['cases']) != count or 'P9-06' not in groups[name]['consumerSteps']:
            raise ValueError(f'P9-06 {name} fixtures changed')
    plans = [c for c in groups['heightCut']['cases'] if c['classification'] == 'plan-adaptation']
    if any('P9-D008' not in c.get('decisions', []) for c in plans):
        raise ValueError('A height-cut plan adaptation is not P9-D008')
    corrections = [c for c in groups['pan']['cases'] if c['classification'] == 'source-and-correction']
    if any('P9-F008' not in c.get('findings', []) for c in corrections):
        raise ValueError('A pan correction is not P9-F008')
    options = {c['id']: c for c in groups['options']['cases'] if c.get('owner') == 'P9-06'}
    if sorted(options) != sorted(MAP_VIEW_OPTIONS | MAP_VIEW_RETIRED_OPTIONS):
        raise ValueError('P9-06 option fixtures differ: ' + ', '.join(sorted(options)))
    for cid, field in MAP_VIEW_RETIRED_OPTIONS.items():
        if options[cid]['input']['field'] != field:
            raise ValueError(f'P9-06 retired option {cid} is not {field}')
    for cid, (field, preference, _) in MAP_VIEW_OPTIONS.items():
        c = options[cid]
        if c['input']['field'] != field or c['expected']['adapted'] != {'scope': 'local', 'preference': preference, 'default': False} \
                or 'P9-D009' not in c.get('decisions', []):
            raise ValueError(f'P9-06 option {cid} is not local, default off and P9-D009')
    compiled = [(re.compile(p), d) for p, d in MAP_VIEW_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-06' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-06 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': MAP_VIEW_DESTINATIONS[match[1]][0]})
    unused = [MAP_VIEW_RULES[i][0] for i in range(len(MAP_VIEW_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-06']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step['closureActions']}:
        raise ValueError(f'P9-06 denominators changed: {counts}')
    if sorted(MAP_VIEW_ROWS) != sorted(step['rows']):
        raise ValueError('P9-06 rows differ from the review')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-06']
    if sum(t['count'] for t in texts) != step['consumerTexts']:
        raise ValueError('P9-06 consumer texts changed')
    for binding, (_, witnesses) in MAP_VIEW_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-07',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Labelled View height-cut slider, Shift+wheel and Alt/Option step keys, drag pan for every button and tool with Ctrl/Shift factors, '
                         'local hide-trees option (the drawing-range option is not ported, P9-06-A07); no simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(MAP_VIEW_ROWS), 'consumerTexts': step['consumerTexts'],
                   'fixtureCases': sum(MAP_VIEW_FIXTURES.values()) + len(MAP_VIEW_OPTIONS)},
        'decisions': step['decisions'],
        'storage': {'key': 'freetrain-online.map-view.v1', 'fallback': {'hideTrees': False}},
        'options': [{'fixture': k, 'source': v[0], 'preference': v[1], 'registry': v[2]} for k, v in MAP_VIEW_OPTIONS.items()],
        'retiredOptions': [{'fixture': k, 'source': v, 'disposition': 'P9-06-A07'} for k, v in MAP_VIEW_RETIRED_OPTIONS.items()],
        'gestures': {'panThreshold': 5, 'panFactors': {'ctrl': 2, 'shift': 2, 'both': 4}, 'cutWheel': 'Shift+wheel, one level per event',
                     'cutKeys': 'Alt/Option with - / + / =', 'zoom': 'plain wheel, pinch and - / + / =', 'browserZoom': 'Ctrl/Cmd'},
        'fixtures': {name: [c['id'] for c in groups[name]['cases']] for name in MAP_VIEW_FIXTURES} | {'options': sorted(MAP_VIEW_OPTIONS)},
        'adaptations': MAP_VIEW_ADAPTATIONS,
        'findings': MAP_VIEW_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in MAP_VIEW_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': MAP_VIEW_TEXTS, 'step': t['step']} for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in MAP_VIEW_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-07: train tracking and map navigation -----------------------------------------------
TRACKING_CORE = [UI + 'TrainInformation.svelte', UI + 'App.svelte', UI + 'MapView.svelte', UI + 'lib/train-information.ts', UT + 'train-information.test.ts',
                 BR + 'train-information.spec.ts', BR + 'map-overview.spec.ts', TRACKING_DOC]
OVERVIEW = [UI + 'MapOverview.svelte', UI + 'lib/map-overview.ts', UI + 'MapView.svelte', UT + 'map-overview.test.ts', BR + 'map-overview.spec.ts', TRACKING_DOC]
TRACKING_DESTINATIONS = {
    'open-map': ('MenuItem_OpenMap (Ctrl+M, addView(new MapView())) → Ctrl+M gives the single map view keyboard focus; the menu item '
                 'went with P9-03-A14 (P9-D007, P9-07-A06; runtime from P9-03)', [UI + 'App.svelte', UI + 'lib/game-ui.ts', UT + 'menu-registry.test.ts', BR + 'menus.spec.ts', TRACKING_DOC]),
    'tracking-menu': ('MapView 列車追跡(&T) (creates or brings TrainTrackingWindow to front) → View → Train information opens the Train '
                      'information panel (P9-07-A07, P9-03-A14)', [UI + 'lib/game-ui.ts', UI + 'App.svelte', BR + 'map-overview.spec.ts', TRACKING_DOC]),
    'info-select': ('TrainInformationWindow buttonSelect/populateMenu/MenuHandler → the Train information panel selector in nested group order; '
                    'groups are headings (P5-25)', TRACKING_CORE),
    'info-move': ('TrainInformationWindow 移動 (onMove, updateTrackButton) → Move frames the current head once in the map view, enabled only '
                  'for a placed train, and ends following (P5-25)', TRACKING_CORE),
    'info-state': ('TrainInformationWindow onStateChanged (nonPersistentStateListeners) → name, state, cars, capacity and passengers '
                   'with the integer percentage, read live from the fleet (P5-25)', TRACKING_CORE),
    'tracking-select': ('TrainTrackingWindow buttonSelect/populateMenu/MenuHandler → the same Train information panel selector; following keeps its '
                        'train when another is selected (P9-07-A01)', TRACKING_CORE),
    'tracking-move': ('TrainTrackingWindow 移動(&M) (onMove, updateTrackButton) → Move, enabled for a placed train (P9-07-A01)', TRACKING_CORE),
    'tracking-toggle': ('TrainTrackingWindow 追跡(&T) (TrainTrackingOn, trackingtoTrain on every paint) → Follow train (aria-pressed): the map '
                        'stays on the head car through moves, reversal and Outside return; pan or minimap centring releases it; zoom keeps '
                        'it; unplaced, withdrawn, sold or replaced trains stop it; a reconnection to the same world resumes it '
                        '(P9-07-A02–A05)', TRACKING_CORE + [UI + 'MapOverview.svelte']),
    'tracking-state': ('TrainTrackingWindow onStateChanged → the same live information; Follow and Move disable for an unplaced train '
                       '(P9-07-A04)', TRACKING_CORE),
}
_INFO = r'core/controllers/rail/TrainInformationWindow\.cs'
_TRACK = r'core/views/map/TrainTrackingWindow\.cs'
_SELECT = r'(\d+:this\.buttonSelect:Click|\d+:mi:Click|control:this\.buttonSelect =|control:mi =|delegate:new System\.EventHandler\(this\.buttonSelect_Click\)|delegate:new EventHandler\(new MenuHandler)'
_MOVE = r'(control:this\.buttonTrack =|delegate:new CommandHandler\(updateTrackButton\))'
TRACKING_RULES = [
    (r'^(ui|surface):core/framework/MainWindow\.cs:.*MenuItem_OpenMap', 'open-map'),
    (r'^(ui|surface):core/views/map/MapView\.cs:.*menuItem_trainTracking', 'tracking-menu'),
    (rf'^(ui|surface):{_INFO}:{_SELECT}', 'info-select'),
    (rf'^(command:{_INFO}:buttonTrack$|surface:{_INFO}:{_MOVE})', 'info-move'),
    (rf'^surface:{_INFO}:delegate:new TrainHandler\(onStateChanged\)', 'info-state'),
    (rf'^(ui|surface):{_TRACK}:{_SELECT}', 'tracking-select'),
    (rf'^(command:{_TRACK}:buttonTrack$|surface:{_TRACK}:{_MOVE})', 'tracking-move'),
    (rf'^(ui|surface):{_TRACK}:(\d+:this\.TrainTrackingOn:CheckedChanged|control:this\.TrainTrackingOn =|delegate:new System\.EventHandler\(this\.TrainTrackingOn_CheckedChanged\))', 'tracking-toggle'),
    (rf'^surface:{_TRACK}:delegate:new TrainHandler\(onStateChanged\)', 'tracking-state'),
]
TRACKING_ADAPTATIONS = [
    {'id': 'P9-07-A01', 'topic': 'TrainTrackingWindow becomes the View panel train section (P9-D007)',
     'source': 'A tool window per map view with its own train popup (nested groups), name/state/passengers/capacity/length labels, 移動 and a 追跡 toggle button; '
               'TrainInformationWindow is a second window with the same selection and 移動, moving the primary map view.',
     'port': 'One map view, so one train section: the nested selector, the same live information, Move and Follow train (aria-pressed). '
             'Selecting another train never changes the followed one (stable TrainId). Since P9-03-A14 it is its own Train information panel.'},
    {'id': 'P9-07-A02', 'topic': 'Re-framing cadence and point',
     'source': 'trackingtoTrain runs in MapView.OnPaint and calls moveTo(head location) whenever the head voxel differs from the last one, '
               'centring the voxel\'s projected origin.',
     'port': 'Every animation frame re-centres on the head car\'s drawn centre (smooth motion included), at the unobscured centre beside an open panel.'},
    {'id': 'P9-07-A03', 'topic': 'Release on user pan (MAN-W10)',
     'source': 'Tracking stays on: a user scroll holds only until the train moves to another voxel.',
     'port': 'A drag or wheel pan, or centring from the minimap, ends following; zoom keeps it (P5-25 rule, extended to the minimap).'},
    {'id': 'P9-07-A04', 'topic': 'Unplaced and removed trains',
     'source': 'selectTrain and trackingtoTrain uncheck and disable 追跡 when the train is unplaced; updateTrackButton disables 移動.',
     'port': 'Move and Follow disable for an unplaced train; withdrawal, sale or world replacement stop following and replacement clears the selection.'},
    {'id': 'P9-07-A05', 'topic': 'Reconnection (no source counterpart)',
     'source': 'A local game has no connection to lose.',
     'port': 'A dropped connection pauses following without clearing it; reconnecting to the same world resumes it while the train is placed, '
             'with the camera and map focus kept. This replaces the P5-25 rule that a disconnect stopped following.'},
    {'id': 'P9-07-A06', 'topic': 'View → Map (P9-D007)',
     'source': 'MenuItem_OpenMap (Ctrl+M) adds another MapView window, each with its own scroll, height cut and tracking window.',
     'port': 'One map view per page; Ctrl+M focuses it (View → Map went with P9-03-A14). The minimap and Follow train cover looking at another place or train.'},
    {'id': 'P9-07-A07', 'topic': 'Map-view 列車追跡 menu item',
     'source': 'The map window\'s View menu item creates the tracking window or brings it to front.',
     'port': 'View → Train information carries it and opens the Train information panel (P9-03-A14).'},
    {'id': 'P9-07-A08', 'topic': 'Embedded minimap (port addition, P9-D002)',
     'source': 'No overview map: PreviewMapWindow is an unconsumed full-scale preview-world view (P9-D014).',
     'port': 'A flat-colour plan (water and land by height, roads, rails, buildings, stations) with the viewport frame, above the map navigation. '
             'Click, tap, drag or the arrow keys/Home centre the map; it follows pans, zooms and tracking. A navigation button collapses it; it starts '
             'open on wide screens and collapsed on narrow ones. The View switch Show minimap (owner direction 7 December) is local per browser, '
             'default on. No protocol or save change.'},
]
TRACKING_FINDINGS = [
    {'id': 'P9-07-F001', 'finding': 'TrainTrackingWindow.selectTrain calls onStateChanged(train) before its train==null branch, so a null selection would '
                                    'throw on train.stateDisplayText. populateMenu only offers trains, so it is unreachable; no port effect.'},
]
TRACKING_ROWS = {
    'MAN-A13': ('partial', ['P9-12'], 'Train framing (Move) versus continuous tracking (Follow) with a stable TrainId selection, through moves, reversal, '
                                      'Outside return, removal and reconnection; station data and lists remain with P9-12.'),
    'MAN-E03': ('partial', ['P9-12'], 'Train tracking is the Train information panel (View → Train information); multiple map windows are one view with the minimap '
                                      'and Follow (P9-D007, P9-D002); the station list and inspectors remain with P9-12.'),
    'MAN-M02': ('closed', [], 'Ctrl+M focuses the map; train information and tracking are the Train information panel; height cut was P9-06; '
                              'the debug window stays excluded.'),
    'MAN-O03': ('closed', [], 'Balance sheet, the View reports, train information and tracking are reachable; video recorder and debug stay excluded.'),
    'MAN-W10': ('partial', ['P9-12'], 'Train information selects a train and shows name, state and passengers/occupancy; Move frames it in the map view. '
                                      'The land-value status-bar report remains with P9-12.'),
}
TRACKING_TEXTS = 'No P9-07 consumer texts: the tracking and minimap strings are new EN/JA locale keys reviewed in this slice.'
OVERVIEW_STORAGE = ("overviewPreferenceKey = 'freetrain-online.minimap.v1'", 'defaultOverviewPreference: OverviewPreference = { visible: true }')


def build_tracking(review):
    compiled = [(re.compile(p), d) for p, d in TRACKING_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-07' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-07 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': TRACKING_DESTINATIONS[match[1]][0]})
    unused = [TRACKING_RULES[i][0] for i in range(len(TRACKING_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-07']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step['closureActions']}:
        raise ValueError(f'P9-07 denominators changed: {counts}')
    if sorted(TRACKING_ROWS) != sorted(step['rows']):
        raise ValueError('P9-07 rows differ from the review')
    if sorted(step['decisions']) != ['P9-D002', 'P9-D007']:
        raise ValueError('P9-07 decisions changed')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-07']
    if sum(t['count'] for t in texts) != step.get('consumerTexts', 0):
        raise ValueError('P9-07 consumer texts changed')
    for binding, (_, witnesses) in (TRACKING_DESTINATIONS | {'minimap': ('', OVERVIEW)}).items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    module = (ROOT / UI / 'lib/map-overview.ts').read_text(encoding='utf-8')
    if any(text not in module for text in OVERVIEW_STORAGE):
        raise ValueError('The minimap switch is not local, default on')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-07',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Train information panel with Move and Follow (View → Train information, P9-03-A14), Ctrl+M focus, following across a '
                         'reconnection, and the embedded minimap with its local Show minimap switch; no simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(TRACKING_ROWS), 'consumerTexts': step.get('consumerTexts', 0), 'fixtureCases': 0},
        'decisions': step['decisions'],
        'minimap': {'decision': 'P9-D002', 'adaptation': 'P9-07-A08', 'storage': {'key': 'freetrain-online.minimap.v1', 'fallback': {'visible': True}},
                    'registry': ['minimap', 'minimap-toggle', 'minimap-centre'],
                    'content': ['water', 'land by height', 'roads', 'rails', 'buildings', 'stations', 'viewport'],
                    'keys': {'arrows': 'a sixteenth of the world', 'shiftArrows': 'a quarter', 'home': 'the middle'},
                    'witnesses': OVERVIEW},
        'adaptations': TRACKING_ADAPTATIONS,
        'findings': TRACKING_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in TRACKING_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': TRACKING_TEXTS, 'step': t['step']} for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in TRACKING_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-08: messages and error presentation --------------------------------------------------
MESSAGE_CORE = [UI + 'lib/messages.ts', UI + 'App.svelte', UT + 'messages.test.ts', BR + 'messages.spec.ts', MESSAGES_DOC]
MESSAGE_DESTINATIONS = {
    'style': ('ConfigDialog radioMsgBox/radioStatus (onRadioMsgStyle, GlobalOptions.showErrorMessageBox) → Settings → Game message display: '
              'Show a message box / Show in the news ticker (the status-bar choice), local per browser, default the news ticker (P9-D005, '
              'P9-08-A02, OWNER-MESSAGE-TICKER-2026-12-08)',
              MESSAGE_CORE + [UI + 'MessageSettings.svelte']),
    'display-time': ('ConfigDialog msgStatusLength TrackBar (1..10, GlobalOptions.messageDisplayTime 3) → retired with the status line '
                     '(OWNER-MESSAGE-TICKER-2026-12-08): a ticker message stays until a newer one replaces it; a stored display time is ignored '
                     '(P9-08-A08)', MESSAGE_CORE + [UI + 'MessageSettings.svelte']),
    'status-timer': ('MainWindow.updateStatusBar on the 500 ms timerStatusBarUpdate → retired (OWNER-MESSAGE-TICKER-2026-12-08): the news ticker\'s '
                     'latest line replaces the timed status line, and a hidden live region announces each message once (P9-08-A08)',
                     MESSAGE_CORE + [UI + 'NewsTicker.svelte']),
    'error-ok': ('ErrorMessageBox OK (okButton, DialogResult.OK) → OK in the Error dialog and on each persistent message; Escape also closes the '
                 'dialog and focus returns to its opener (P9-08-A01, P9-08-A03)', MESSAGE_CORE + [UI + 'ErrorDetails.svelte']),
    'error-detail': ('ErrorMessageBox detail (read-only, multiline, message and every inner exception\'s stack) → the read-only error details with '
                     'the build, protocol, content-set and world identity and the recent messages, with Copy details (MAN-O11, P9-08-A03)',
                     MESSAGE_CORE + [UI + 'ErrorDetails.svelte', UI + 'lib/app-identity.ts']),
    'progress': ('Splash.updateMessage (ProgressHandler during Core.init plugin loading) → the session gate\'s live loading, connecting and '
                 'synchronizing status; bundled content needs no per-plugin progress (P9-08-A06)', [UI + 'SessionGate.svelte', BR + 'session-lifecycle.spec.ts', MESSAGES_DOC]),
}
_CONFIG = r'core/framework/ConfigDialog\.cs'
_BOX = r'core/framework/ErrorMessageBox\.cs'
MESSAGE_RULES = [
    (rf'^(ui|surface):{_CONFIG}:(\d+:this\.radio(Status|MsgBox):CheckedChanged|control:this\.radio(Status|MsgBox) =|delegate:new System\.EventHandler\(this\.onRadioMsgStyle\))', 'style'),
    (rf'^surface:{_CONFIG}:control:this\.msgStatusLength =', 'display-time'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new System\.EventHandler\(this\.updateStatusBar\)', 'status-timer'),
    (rf'^(ui|surface):{_BOX}:(\d+:this\.okButton:Click|control:this\.okButton =|delegate:new System\.EventHandler\(this\.okButton_Click\)|dialog-result:this\.okButton\.DialogResult)', 'error-ok'),
    (rf'^surface:{_BOX}:control:this\.detail =', 'error-detail'),
    (r'^surface:core/framework/MainWindow\.cs:delegate:new ProgressHandler\(s\.updateMessage\)', 'progress'),
]
# The display-time rows keep the P9-02 fixture values as the source record; the port retired the preference
# (OWNER-MESSAGE-TICKER-2026-12-08, P9-08-A08).
MESSAGE_OPTIONS = {
    'opt-show-error-message-box': ('showErrorMessageBox', 'style', 'ticker'),
    'opt-message-display-time': ('messageDisplayTime', 'retired', 3),
    'opt-display-time-zero': ('messageDisplayTime', 'retired', 3),
    'opt-display-time-eleven': ('messageDisplayTime', 'retired', 3),
    'opt-display-time-ten': ('messageDisplayTime', 'retired', 10),
}
MESSAGE_ADAPTATIONS = [
    {'id': 'P9-08-A01', 'topic': 'Message box style (P9-D005)',
     'source': 'showError opens a modal MessageBox (Stop icon, OK, ProductName caption); the modal loop also stops the clock timer.',
     'port': 'A persistent, non-modal message with the error icon and OK, announced as an alert, among the notices at the lower left. It never takes '
             'focus or pauses shared time; the newest four show and older ones surface as these are dismissed.'},
    {'id': 'P9-08-A02', 'topic': 'Settings controls',
     'source': 'ConfigDialog groupBox1 エラーメッセージの表示: two radio buttons and a TrackBar, applied on OK into the application options file.',
     'port': 'Settings → Game message display: Show news ticker first, then a select with the two source choices (Show a message box / Show in '
             'the news ticker), applied at once and kept in localStorage (freetrain-online.messages.v1) with a per-field fallback. The shell keeps '
             'its controls square, so the radio pair is a select. The display-time slider is retired (P9-08-A08).'},
    {'id': 'P9-08-A03', 'topic': 'ErrorMessageBox and bug reports (MAN-O11/W12)',
     'source': 'Unhandled exceptions open ErrorMessageBox (エラーが発生しました, the message and stacks, OK) and write errorreport_*.log and '
               'errordata_*.ftgt beside the executable; a 「バグを報告する」 link to the retired wiki is hidden.',
     'port': 'An unexpected browser error (window error or unhandled rejection; cancellations excluded) is always a persistent message with Details. '
             'The Error dialog shows a read-only, copyable report: build, protocol, content set and packs, world epoch/revision/ruleset, role, game '
             'time, language, browser, the error and its causes, the 20 newest messages and a prompt for the steps. Only a real unexpected error '
             'opens it. No files are written, the world itself is never included, and no report site is linked.'},
    {'id': 'P9-08-A04', 'topic': 'Command results and connection failures',
     'source': 'Controllers call showError for rule failures; a local game has no server confirmation or connection.',
     'port': 'Every rejected command and connection failure (unavailable, unresolved, failed leave) is one error message, read synchronously from '
             'the shell model so none is lost. An accepted command posts no message: by owner direction "Confirmed by server" was removed as '
             'debug-level noise. Rejections also stay beside the tool or panel edit that caused them.'},
    {'id': 'P9-08-A05', 'topic': 'News ticker (port addition, OWNER-NEWS-TICKER-2026-12-08)',
     'source': 'ExAV keeps no message history: a status message is gone once it clears.',
     'port': 'An unlabelled box (at most 600 px, narrowing with the window) floating left of the map controls shows exactly one message, the latest, with its '
             'game time. Clicking it expands a read-only, '
             'scrollable text area of up to 200 messages, newest first: rejections, connection and unexpected errors, clock halts and the P8 rescue (always, no longer behind a switch), loan and market notices. Settings → Show news ticker hides it, '
             'per browser, default on. It is not a live region, so each message is announced once by the hidden live region or its own notice.'},
    {'id': 'P9-08-A06', 'topic': 'Start-up progress',
     'source': 'Splash.updateMessage shows plugin-loading progress during Core.init.',
     'port': 'Content is bundled, so there is no per-plugin progress; the session gate\'s polite status reports loading, connecting and synchronizing.'},
    {'id': 'P9-08-A07', 'topic': 'Repeated client errors',
     'source': 'Each unhandled exception opens its own modal box.',
     'port': 'The same unexpected error again within 5 s is not posted twice, so a failure that repeats every frame cannot flood the messages.'},
    {'id': 'P9-08-A08', 'topic': 'Status line retired (OWNER-MESSAGE-TICKER-2026-12-08)',
     'source': 'statusText shows a message in the status bar for messageDisplayTime seconds (default 3, 1..10), cleared by the 500 ms '
               'timerStatusBarUpdate on the first tick strictly after the deadline.',
     'port': 'Owner direction: the status-bar style shows messages in the news ticker instead. There is no visible status line, no display time '
             'and no clearing tick; a message stays the ticker\'s latest line until a newer one arrives, with no fallback when the ticker is '
             'hidden. A visually hidden polite live region announces each such message once (the error icon\'s alternative text marks errors). '
             'A stored "status" style reads as the ticker and a stored display time is ignored. The P9-02 timing fixtures remain the source record.'},
]
MESSAGE_FINDINGS = [
    {'id': 'P9-08-F001', 'finding': 'ErrorMessageBox joins the message and stacks with "\\n", which a Windows multiline TextBox does not break on '
                                    '(it needs "\\r\\n"), so the details ran together. Presentation only; the port shows each part on its own line.'},
    {'id': 'P9-08-F002', 'finding': 'MainWindow.statusText always sets the error icon, so the non-error writers are shown as errors too: '
                                    'LandValueInspector (地価：…, the MAN-W10 land-value report left to P9-12) and Mountain2Controller (… - 修正しました). '
                                    'The port shows the icon for errors only; confirmations and notices have none.'},
]
MESSAGE_ROWS = {
    'MAN-A15': ('partial', ['P9-09', 'P9-14'], 'The game-message presentation is a local Setting beside the shared bankruptcy controls (the display time '
                                               'retired with the status line); labels, fonts and poles were delivered earlier. Effects remain with P9-09 '
                                               'and the remaining options with P9-14.'),
    'MAN-M06': ('partial', ['P9-09', 'P9-14'], 'Options → error-message presentation is delivered (P9-D005); station-name visibility was delivered earlier. '
                                               'Sound effects remain with P9-09 and the option sweep with P9-14; BGM stays deferred.'),
    'MAN-O11': ('partial', ['P9-13'], 'Error details carry the build, protocol and content-set identity, the error and its causes, recent messages and a '
                                      'steps prompt, as selectable, copyable text. About and installed-content diagnostics remain with P9-13.'),
    'MAN-W12': ('partial', ['P9-13', 'P9-HELP'], 'Operation failures are explained in the news ticker, persistent messages and the ticker history, and an '
                                                 'error report gives what a bug report needs. Incompatible-save diagnosis stays with P9-13/P10; the help text with P9-HELP.'),
}
MESSAGE_TEXTS = {
    'core/framework/ErrorMessageBox.cs': 'this.Text エラー → errorTitle; msg エラーが発生しました → errorOccurred; okButton &OK → messageOk; the detail '
                                         'placeholder becomes the report; linkLabel1 バグを報告する and its wiki TargetUrl are hidden in the source and not '
                                         'reproduced; Name literals are designer identifiers.',
    'core/framework/ErrorMessageBoxPartial.cs': 'ErrorReportName/ErrorDataName file names are replaced by Copy details (P9-08-A03); the detail.Text '
                                                'concatenations become errorDetails (message, stack, each cause).',
}
MESSAGE_STORAGE = ("messagePreferencesKey = 'freetrain-online.messages.v1'",
                   "defaultMessagePreferences: MessagePreferences = { style: 'ticker', ticker: true }")


def status_clear(case):
    """Closed form: the first tick phase + k·500 > shown + N·1000 (statusBarTime < Now), from the last replacement."""
    i = case['input']
    shown = ([i['shownAtMs']] + i['replacedAtMs'])[-1]
    deadline = shown + i['seconds'] * 1000
    cleared = i['tickPhaseMs'] + ((deadline - i['tickPhaseMs']) // 500 + 1) * 500
    return {'deadlineMs': deadline, 'clearedAtMs': cleared, 'visibleMs': cleared - i['shownAtMs']}


def build_messages(review, fixtures):
    compiled = [(re.compile(p), d) for p, d in MESSAGE_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-08' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-08 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': MESSAGE_DESTINATIONS[match[1]][0]})
    unused = [MESSAGE_RULES[i][0] for i in range(len(MESSAGE_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-08']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step['closureActions']}:
        raise ValueError(f'P9-08 denominators changed: {counts}')
    if sorted(MESSAGE_ROWS) != sorted(step['rows']):
        raise ValueError('P9-08 rows differ from the review')
    if sorted(step['decisions']) != ['P9-D005', 'P9-D017']:
        raise ValueError('P9-08 decisions changed')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-08']
    if sum(t['count'] for t in texts) != step.get('consumerTexts', 0) or sorted(t['path'] for t in texts) != sorted(MESSAGE_TEXTS):
        raise ValueError('P9-08 consumer texts changed')
    for binding, (_, witnesses) in (MESSAGE_DESTINATIONS | {'ticker': ('', [UI + 'NewsTicker.svelte', UI + 'MapView.svelte'])}).items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    module = (ROOT / UI / 'lib/messages.ts').read_text(encoding='utf-8')
    if any(text not in module for text in MESSAGE_STORAGE):
        raise ValueError('The message preference is not local with the source defaults')
    groups = fixtures['groups']
    cases = {c['id']: c for c in groups['messages']['cases']}
    timing = []
    for case in cases.values():
        if not case['id'].startswith('msg-'):
            continue
        derived = status_clear(case)
        if derived != case['expected']['source']:
            raise ValueError('Status timing differs from the fixture: ' + case['id'])
        timing.append({'fixture': case['id'], **derived})
    for case_id, presentation in (('error-status-mode', 'timed'), ('error-box-mode', 'persistent')):
        adapted = cases[case_id]['expected']['adapted']
        if (adapted['presentation'], adapted['audibleCue'], adapted['announcement'], adapted['pausesSharedClock']) != (presentation, None, True, False):
            raise ValueError('Message presentation differs from the fixture: ' + case_id)
    if cases['plan-timed-message']['expected']['adapted']['clearedWithinMs'] != [3000, 3500] or \
            cases['plan-persistent-message']['expected']['adapted']['dismissal'] != 'explicit':
        raise ValueError('Message plan modes changed')
    options = {c['id']: c for c in groups['options']['cases']}
    for case_id, (field, _, value) in MESSAGE_OPTIONS.items():
        case = options[case_id]
        if case['input']['field'] != field:
            raise ValueError('Option fixture field changed: ' + case_id)
        expected = case['expected'].get('adapted') or case['expected']['source']
        got = expected.get('value', expected.get('default'))
        if case_id == 'opt-show-error-message-box':
            got = 'ticker' if got == 'timed' else got
        if got != value:
            raise ValueError('Option default differs from the fixture: ' + case_id)
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'One local message system: the owner-directed news ticker, alone or with persistent messages for errors, always-persistent '
                         'unexpected errors with a copyable error report, and silent cues with live announcements; the timed status line is retired '
                         '(OWNER-MESSAGE-TICKER-2026-12-08); no simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(MESSAGE_ROWS), 'consumerTexts': step.get('consumerTexts', 0),
                   'fixtureCases': len(cases) + len(MESSAGE_OPTIONS)},
        'decisions': step['decisions'] + ['OWNER-NEWS-TICKER-2026-12-08', 'OWNER-MESSAGE-TICKER-2026-12-08'],
        'storage': {'key': 'freetrain-online.messages.v1', 'fallback': {'style': 'ticker', 'ticker': True}, 'legacy': {'style': {'status': 'ticker'}, 'ignored': ['displayTime']}},
        'statusTiming': {'tickMs': 500, 'rule': 'source only: ExAV clears on the first tick strictly after shown + displayTime s; retired in the port '
                         '(P9-08-A08)', 'cases': timing},
        'options': [{'fixture': k, 'source': v[0], 'preference': v[1], 'default': v[2]} for k, v in MESSAGE_OPTIONS.items()],
        'ticker': {'owner': 'OWNER-NEWS-TICKER-2026-12-08', 'adaptation': 'P9-08-A05', 'placement': 'first in the map controls (left of zoom)',
                   'collapsed': 'the latest message', 'expanded': 'read-only scrollable text area, newest first', 'history': 200,
                   'setting': 'Settings → Show news ticker, local, default on', 'witnesses': [UI + 'NewsTicker.svelte', UI + 'MapView.svelte'] + MESSAGE_CORE},
        'fixtures': {'messages': sorted(cases), 'options': sorted(MESSAGE_OPTIONS)},
        'adaptations': MESSAGE_ADAPTATIONS,
        'findings': MESSAGE_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in MESSAGE_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': MESSAGE_TEXTS[t['path']], 'step': t['step']} for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in MESSAGE_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-09: sound effects --------------------------------------------------------------------
SOUND_CORE = [UI + 'lib/sound-effects.ts', UI + 'App.svelte', UI + 'SoundEffectControls.svelte', UT + 'sound-effects.test.ts',
              BR + 'sound-effects.spec.ts', SOUND_DOC]
SOUND_DESTINATIONS = {
    'switch': ('MainWindow 設定 → 効果音 → あり/なし (enableSoundEffect/disableSoundEffect and their update handlers, GlobalOptions.enableSoundEffect '
               'saved at once) → Game → Settings → Music & sound, the Sound effects section\'s Play sound effects check box (owner '
               'direction 15 December 2026; an on/off switch in the Game menu before then); one local switch per browser, default on, '
               'that also gates the departure bells (P9-D010, OWNER-SOUND-SWITCH-2026-12-08, P9-09-A01)',
               SOUND_CORE + [UI + 'lib/game-ui.ts', UI + 'lib/browser-audio.ts', UT + 'menu-registry.test.ts', BR + 'menus.spec.ts']),
    'submenu': ('MainWindow menuItem_soundEffect (効果音 submenu) → the single Music & sound item, shared with 音楽, whose panel '
                'switch replaces the あり/なし pair (P9-09-A01)', [UI + 'lib/game-ui.ts', UT + 'menu-registry.test.ts', BR + 'menus.spec.ts', SOUND_DOC]),
    'repeat': ('RepeatableSoundEffectImpl.onTurnEnd (the per-turn queue at lead times 0, interval, 2·interval…) → RepeatableEffect.endOfTurn once per '
               'applied publication, construction 5/200 ms and train 1/300 ms, visible locations only (P9-09-A03, P9-09-A04)', SOUND_CORE),
}
_MAIN = r'core/framework/MainWindow\.cs'
SOUND_RULES = [
    (rf'^command:{_MAIN}:menuItem_(enable|disable)SoundEffect$', 'switch'),
    (rf'^surface:{_MAIN}:control:this\.menuItem_(enable|disable)SoundEffect =', 'switch'),
    (rf'^surface:{_MAIN}:delegate:new CommandHandler\((enable|disable|updateEnable|updateDisable)SoundEffect\)', 'switch'),
    (rf'^surface:{_MAIN}:control:this\.menuItem_soundEffect =', 'submenu'),
    (r'^surface:core/framework/sound/RepeatableSoundEffectImpl\.cs:delegate:new EventHandler\(onTurnEnd\)', 'repeat'),
]
# Production limits per source caller (RepeatableSoundEffectImpl constructor arguments).
SOUND_LIMITS = {'construction': (5, 200), 'train': (1, 300), 'departureBell': (3, 200)}
SOUND_FILES = {'construction': 'construction.wav', 'train': 'train.wav', 'vehiclePurchase': 'vehiclePurchase.wav'}
SOUND_ADAPTATIONS = [
    {'id': 'P9-09-A01', 'topic': 'One switch (P9-D010, OWNER-SOUND-SWITCH-2026-12-08)',
     'source': '設定 → 効果音 → あり/なし sets GlobalOptions.enableSoundEffect (default true) and saves the options at once; the same flag gates '
               'every SoundEffectManager play, departure bells included.',
     'port': 'One local switch, default on, kept per browser in localStorage (freetrain-online.sound.v1, per-field fallback): Game → Settings → '
             'Music & sound → Play sound effects, a check box replacing the あり/なし pair. Owner direction 15 December 2026 moved it there from '
             'the Game menu (where it was an on/off switch from 8 December), beside the music, a local effects volume (default 100 %, a port '
             'addition) and the departure bell preview from Settings. It gates the three effects, the departure bells and the station sound, '
             'and replaces the earlier opt-in Enable sound button. Bell preview stays an explicit button.'},
    {'id': 'P9-09-A02', 'topic': 'Starting audio in a browser',
     'source': 'DirectAudio plays from start-up; if it cannot initialise, a message box explains it and effects are off.',
     'port': 'Browsers refuse audio before a user activation, so output starts at the first trusted click or key press with the switch on '
             '(Web Audio resumed, the bell element unlocked by a muted play). Nothing heard before then is queued or replayed later. Hidden tabs '
             'are silent and stop playing effects.'},
    {'id': 'P9-09-A03', 'topic': 'A turn is one applied publication',
     'source': 'ConstructionSite and Train.move request the effect during the clock tick; the queue plays at the end of that turn.',
     'port': 'The browser sees the simulation through publications (5 Hz for railway worlds), so each applied publication is one turn. Steps are '
             'read from the published state: a construction cell whose state rose (one request per step; a completed site is replaced by its '
             'building in the same step) and a train whose move count rose, at its current head while that is inside the world. The limits '
             'apply per publication, also at Fastest where one publication spans several minutes. Snapshots, reconnects and world '
             'replacements start a new baseline, so nothing is replayed.'},
    {'id': 'P9-09-A04', 'topic': 'Visibility',
     'source': 'MapView.isVisibleInAny(loc): the location is inside any open map window.',
     'port': 'The single map view (P9-D007): the location is inside the viewport and not above the height cut, the test the departure bells '
             'already use. Peers\' construction and trains are heard where they are visible on this map.'},
    {'id': 'P9-09-A05', 'topic': 'Purchase and placement sound',
     'source': 'TrainPlacementController plays vehiclePurchase.wav asynchronously after a successful placement or removal; TrainTradingDialog '
               'plays it synchronously after creating the trains and before the spend.',
     'port': 'Played once, asynchronously, when the server accepts this player\'s own purchase, placement or removal (P9-D010); a rejected command '
             'is silent and a peer\'s purchase is not heard. A reverse is silent, as in the source. The browser never blocks for a sound.'},
    {'id': 'P9-09-A06', 'topic': 'Audio unavailable',
     'source': 'If DirectAudio fails, both menu items are disabled and enableSoundEffect becomes false (not saved).',
     'port': 'Without Web Audio the Sound effects check box and volume are disabled and the stored choice is kept.'},
]
SOUND_FINDINGS = [
    {'id': 'P9-09-F001', 'finding': 'P9-F007 records that departure bells use the default RepeatableSoundEffectImpl limits (3 concurrent, 200 ms). '
                                    'The P6-20 browser bell player instead plays one bell at a time on one media element, a newer bell restarting it. '
                                    'P9-09 leaves the bells unchanged as scoped; the bell-default-limits fixture is replayed only through the shared '
                                    'limiter model, with no runtime credit.'},
]
SOUND_ROWS = {
    'MAN-A15': ('partial', ['P9-14'], 'Effects and bells play behind one local switch with browser gesture handling; error presentation was delivered '
                                      'by P9-08 and labels, fonts and poles earlier. The remaining ConfigDialog options are P9-14; BGM stays deferred.'),
    'MAN-D05': ('partial', ['P9-13'], 'Bells and the three bundled effects play; the debug tools, external/user-file music and Windows setup stay '
                                      'excluded and bundled MIDI deferred. Content and error diagnosis remain with P9-13.'),
    'MAN-M06': ('partial', ['P9-14'], 'Game → Settings → Sound effects is delivered (P9-D010) beside the game-message presentation (P9-08); music stays '
                                      'deferred (OWNER-AUDIO-2026-10-27). The option sweep remains with P9-14.'),
}
SOUND_TEXTS = ('Debug.Print queue counters in RepeatableSoundEffectImpl.play/onTurnEnd are developer output, never shown to a player; no locale '
               'text. The section and switch wording are the new EN/JA keys soundEffects (効果音) and soundEffectsEnabled (効果音を鳴らす).')
SOUND_STORAGE = ("soundPreferencesKey = 'freetrain-online.sound.v1'", 'defaultSoundPreferences: SoundPreferences = { effects: true, volume: 1 }')


def repeat_turns(case):
    """Closed form of RepeatableSoundEffectImpl per turn: prune finished states from the front, then each visible
    request queues while overlap + queue < limit; the end of turn plays the queue at k·interval when effects are on."""
    limit, interval = SOUND_LIMITS[case['input']['effect']]
    states, out = [], []
    for turn in case['input']['turns']:
        if len(states) != len(turn['playing']):
            raise ValueError('Fixture playing flags do not match the kept states: ' + case['id'])
        states = list(turn['playing'])
        first = next((i for i, playing in enumerate(states) if playing), len(states))
        states = states[first:]
        visible = sum(turn['requests'])
        queued = max(0, min(visible, limit - len(states)))
        played = [k * interval for k in range(queued)] if case['input']['effectsEnabled'] else []
        out.append({'overlap': len(states), 'queued': queued, 'dropped': visible - queued, 'invisible': len(turn['requests']) - visible,
                    'playedMs': played, 'states': len(states) + len(played)})
        states += [True] * len(played)
    return {'limit': limit, 'intervalMs': interval, 'turns': out}


def trigger_rule(case):
    """The port trigger each effectTriggers case is bound to, and the sound it gives."""
    i, source = case['input'], case['expected']['source']
    op = i['operation']
    if op == 'constructionStep':
        return 'construction cell state rise between publications', 'construction.wav' if source['stateAfter'] != i['state'] else None
    if op == 'trainMove':
        return 'train move count rise with the head inside', 'train.wav' if i['head'] == 'inside' else None
    if op == 'placementClick':
        action = source['action']
        return ('own accepted deployFleet ' + {'placed': 'place', 'removed': 'withdraw', 'reversed': 'reverse'}.get(action, '(rejected)'),
                'vehiclePurchase.wav' if action in ('placed', 'removed') else None)
    if op == 'purchaseOk':
        return 'own accepted tradeFleet buy', 'vehiclePurchase.wav'
    if op in ('soundMenu', 'soundInitFailure'):
        return 'local switch', None
    raise ValueError('Unknown effect trigger: ' + case['id'])


def build_sound(review, fixtures):
    compiled = [(re.compile(p), d) for p, d in SOUND_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-09' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-09 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': SOUND_DESTINATIONS[match[1]][0]})
    unused = [SOUND_RULES[i][0] for i in range(len(SOUND_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-09']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step.get('closureActions', 0)}:
        raise ValueError(f'P9-09 denominators changed: {counts}')
    if sorted(SOUND_ROWS) != sorted(step['rows']):
        raise ValueError('P9-09 rows differ from the review')
    if step['decisions'] != ['P9-D010']:
        raise ValueError('P9-09 decisions changed')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-09']
    if sum(t['count'] for t in texts) != step.get('consumerTexts', 0) or [t['path'] for t in texts] != ['core/framework/sound/RepeatableSoundEffectImpl.cs']:
        raise ValueError('P9-09 consumer texts changed')
    for binding, (_, witnesses) in SOUND_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    module = (ROOT / UI / 'lib/sound-effects.ts').read_text(encoding='utf-8')
    if any(text not in module for text in SOUND_STORAGE):
        raise ValueError('The sound-effect switch is not local, default on')
    for effect, (limit, interval) in SOUND_LIMITS.items():
        if f'{effect}: {{ limit: {limit}, intervalMs: {interval} }}' not in module:
            raise ValueError('Repeat limits differ from the source callers: ' + effect)
    groups = fixtures['groups']
    repeat = {c['id']: c for c in groups['repeatableEffects']['cases']}
    for case in repeat.values():
        if repeat_turns(case) != case['expected']['source']:
            raise ValueError('Repeat queue differs from the fixture: ' + case['id'])
    trig = {c['id']: c for c in groups['effectTriggers']['cases']}
    bound = []
    for case in trig.values():
        rule, sound = trigger_rule(case)
        expected = case['expected'].get('adapted', {}).get('own') if case['classification'] == 'plan-adaptation' else case['expected']['source'].get('sound')
        if sound != expected:
            raise ValueError('Effect trigger differs from the fixture: ' + case['id'])
        bound.append({'fixture': case['id'], 'trigger': rule, 'sound': sound})
    plan = trig['plan-own-and-peer-purchase']
    if plan.get('decisions') != ['P9-D010'] or plan['expected']['adapted'] != {'own': 'vehiclePurchase.wav', 'peer': None}:
        raise ValueError('Own-purchase plan changed')
    if [trig[f'sound-menu-{c}']['expected']['source']['savedImmediately'] for c in ('on', 'off')] != [True, True] or \
            trig['sound-unavailable']['expected']['source']['menusEnabled'] is not False:
        raise ValueError('Sound menu fixtures changed')
    option = next(c for c in groups['options']['cases'] if c['id'] == 'opt-enable-sound-effect')
    if option['expected']['source']['default'] is not True or option['expected']['adapted'] != {'scope': 'local', 'preference': 'soundEffects', 'default': True}:
        raise ValueError('Sound option fixture changed')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'construction.wav, train.wav and vehiclePurchase.wav play at their source triggers with the source repeat limits behind one '
                         'local, default-on sound-effect switch that also gates the departure bells; audio starts at the first click or key press. No '
                         'simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(SOUND_ROWS), 'consumerTexts': step.get('consumerTexts', 0), 'fixtureCases': len(repeat) + len(trig) + 1},
        'decisions': step['decisions'] + ['OWNER-SOUND-SWITCH-2026-12-08'],
        'storage': {'key': 'freetrain-online.sound.v1', 'fallback': {'effects': True, 'volume': 1}},
        'limits': [{'effect': k, 'concurrent': v[0], 'intervalMs': v[1], 'runtime': k != 'departureBell'} for k, v in SOUND_LIMITS.items()],
        'files': [{'effect': k, 'served': 'web/public/assets/effects/' + v, 'source': 'content/bundled-v2/source/trunk/core/res/' + v} for k, v in SOUND_FILES.items()],
        'fixtures': {'repeatableEffects': sorted(repeat), 'effectTriggers': bound, 'options': ['opt-enable-sound-effect']},
        'adaptations': SOUND_ADAPTATIONS,
        'findings': SOUND_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in SOUND_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': SOUND_TEXTS, 'step': t['step']} for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in SOUND_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-10: catalog completion -------------------------------------------------------------------
CATALOG_CORE = [UI + 'BuildingCatalog.svelte', UI + 'lib/building-catalog.ts', UI + 'lib/shell-model.ts', UI + 'App.svelte',
                UT + 'catalog-families.test.ts', BR + 'catalog-families.spec.ts', CATALOG_DOC]
CITY_CORE = CATALOG_CORE + [UI + 'FixedCityControls.svelte', UI + 'lib/fixed-city-edit.ts', UT + 'fixed-city-edit.test.ts', BR + 'city-building.spec.ts']
CATALOG_DESTINATIONS = {
    'menu': ('generic MenuContributionImpl 建物 item and toolbar button (MultiSelectorController.create) → Construction → City buildings and the '
             'City buildings tool, which open the City buildings task and its catalog category (P7-12)', CITY_CORE + [UI + 'lib/game-ui.ts']),
    'cards': ('MultiSelectorController typeBox/typeList (one entry per structure name) → the catalog card list with search, source group/subgroup '
              'filters and author/plugin attribution (P9-10-A09)', CITY_CORE + [UI + 'ObjectProvenance.svelte']),
    'design': ('selectorDesign (designs of one structure name) → the numbered variant buttons of a card, each an exact authored definition',
               CITY_CORE),
    'direction': ('selectorDir → baked orientations as numbered variants and the half-voxel Front direction buttons of the card (P9-10-A09)',
                  CITY_CORE + [UT + 'half-city.test.ts']),
    'height': ('numHeight → the City buildings task height (four-floor steps) shared with the card price and art', CITY_CORE),
    'random': ('cbRandDesign (ランダム) with previewBox_Click and randomize() after each placement → the catalog Random design switch: '
               'choosing a card, and each accepted placement, picks one of its numbered designs at random (P9-10-A09)', CITY_CORE),
    'colour': ('selectorColor/selectorCol2 and their ランダム switches → no bundled definition offers a second colour (P7-12), so the card '
               'shows no colour control and the task names a colour only when one exists (P9-10-A09)', CITY_CORE),
    'detail': ('btnDetail (show categories and maximum population) → the card always shows the source group/subgroup line; population is '
               'the city inspector\'s (P7-13) (P9-10-A09)', CITY_CORE + [UI + 'CityPopulation.svelte']),
    'preview': ('OptionChangedHandler(redrawPreview) → catalog art redraws with the shown appearance (P9-05)',
                CATALOG_CORE + [UI + 'CatalogPreview.svelte', UI + 'lib/catalog-preview.ts']),
    'placement': ('onMouseMove/onClick, CompletionHandler and the construction-site handler → the City buildings task\'s map pick, '
                  'authoritative preview and confirmation (P7-09–P7-12)', CITY_CORE),
}
_GENERIC = r'plugins/jp\.co\.tripod\.chiname\.lib\.generic/'
_MSC = _GENERIC + r'MultiSelectorController\.cs'
CATALOG_RULES = [
    (rf'^(ui|surface):{_GENERIC}MenuContributionImpl\.cs:', 'menu'),
    (rf'^ui:{_MSC}:\d+:this\.(typeBox|typeList):', 'cards'),
    (rf'^surface:{_MSC}:(control:this\.(typeBox|typeList) =|delegate:new System\.EventHandler\(this\.(typeBox|typeList)_SelectedIndexChanged\))', 'cards'),
    (rf'^surface:{_MSC}:(control:this\.selectorDesign =|delegate:new System\.EventHandler\(this\.selectorDesign_indexChanged\))', 'design'),
    (rf'^surface:{_MSC}:(control:this\.selectorDir =|delegate:new System\.EventHandler\(this\.selectorDir_indexChanged\))', 'direction'),
    (rf'^(ui:{_MSC}:\d+:this\.numHeight:|surface:{_MSC}:(control:this\.numHeight =|delegate:new System\.EventHandler\(this\.numHeight_ValueChanged\)))', 'height'),
    (rf'^(ui:{_MSC}:\d+:this\.previewBox:|surface:{_MSC}:(control:this\.cbRandDesign =|delegate:new System\.EventHandler\(this\.previewBox_Click\)))', 'random'),
    (rf'^surface:{_MSC}:(control:this\.(selectorColor|selectorCol2|cbRandColor|cbRandCol2) =|delegate:new System\.EventHandler\(this\.(selectorColor|selectorCol2)_indexChanged\))', 'colour'),
    (rf'^(ui:{_MSC}:\d+:this\.btnDetail:|surface:{_MSC}:(control:this\.btnDetail =|delegate:new System\.EventHandler\(this\.btnDetail_Click\)))', 'detail'),
    (rf'^surface:{_MSC}:delegate:new OptionChangedHandler\(this\.redrawPreview\)', 'preview'),
    (rf'^surface:{_MSC}:(input-hook:public override void on(MouseMove|Click)\(|delegate:new (CompletionHandler|EventHandler\(handler\.handle\)))', 'placement'),
]
# Each P9-01 selector family: its catalog category, exact choices, the task that consumes it, the code that
# must be present in that component and the <select> it retires.
CATALOG_FAMILIES = {
    'electric-poles': ('pole', 4, 'pole', 'TrackControls.svelte', "oncatalog('pole')", '<select aria-label={text.poleType}'),
    'special-rails': ('specialRail', 4, 'garage, bridge, girder, tunnel', 'TrackControls.svelte', "oncatalog('specialRail')", None),
    'speed-limits': ('speed', 3, 'speed', 'TrackControls.svelte', "oncatalog('speed')", '<select aria-label={text.speedValue}'),
    'platforms': ('platform', 3, 'station, Platforms page', 'PlatformControls.svelte', "oncatalog('platform')", '<select aria-label={text.platformStyle}'),
    'passages-stairs': ('passage', 3, 'station, Passages page', 'PassageControls.svelte', "oncatalog('passage')", '<select aria-label={part===\'stairs\'?text.stairMaterial:text.passageMaterial}'),
    'roads': ('road', 3, 'road', 'TrackControls.svelte', "oncatalog('road')", '<select aria-label={text.roadStyle}'),
    'ground-cover': ('ground', 48, 'land, ground cover', 'LandControls.svelte', "oncatalog('ground')", '<select aria-label={text.groundType}'),
    'fences': ('fence', 17, 'land, fences', 'LandControls.svelte', "oncatalog('fence')", '<select aria-label={text.fenceType}'),
    'half-voxel': ('city', 8, 'city', 'FixedCityControls.svelte', 'city-half-choice', '<select aria-label={text.cityHalfSide}'),
    'special-structures': ('structure', 3, 'stadium, terrain rectangle and terrace scopes', 'StadiumControls.svelte', "oncatalog('structure')", None),
    'train-purchase': ('trains panel', 6, 'Trains panel, purchase page', 'FleetControls.svelte', 'model.selectTrain(', None),
}
CATALOG_ADAPTATIONS = [
    {'id': 'P9-10-A01', 'topic': 'One shared catalog',
     'source': 'Each family has its own dialog: combo boxes, list boxes, index selectors, radio buttons and picture boxes.',
     'port': 'Every family is a category of the one Building catalog, in source menu order (Railway, Road, Construction). A task names its '
             'current choice and opens its own category with Choose from catalog; Game → Building catalog browses any category. Station '
             'buildings, city buildings, signals and railway accessories keep opening their category with their task; the other families '
             'open on demand so the map stays clear for placement. Choosing a card opens its task and page and never changes the task\'s command.'},
    {'id': 'P9-10-A02', 'topic': 'Special rails',
     'source': 'MainWindow adds one Rail menu item per SpecialRailContribution (bridge, girder, tunnel, garage), each opening a SpecialPurposeRailController.',
     'port': 'The four tasks stay (tool strip and Railway menu). One Special rails category lists the four contributions with their art; a card '
             'opens its task, and the active task marks its card.'},
    {'id': 'P9-10-A03', 'topic': 'Special structures',
     'source': 'MainWindow adds one Construction menu item per SpecialStructureContribution (soccer stadium, Mountain2, terrace).',
     'port': 'One Special structures category lists the three with their source names and one-line descriptions. Stadium opens the stadium '
             'task; Mountain2 and the terrace open the terrain task in its rectangle and terrace scopes. Mountain2 has no picture, so its card '
             'is text only (no decorative art).'},
    {'id': 'P9-10-A04', 'topic': 'Platforms',
     'source': 'PlatformController platform page: slim unroofed / slim roofed / wide radio buttons, direction picture boxes and a length box.',
     'port': 'Three cards with inline North/East/South/West buttons; the art is the system:thin/fat platform in the chosen direction. Length '
             'and the wide platform\'s second lane stay in the task. Core platform art has no owning plugin, so these cards name no author.'},
    {'id': 'P9-10-A05', 'topic': 'Passages and stairs',
     'source': 'StationPassagewayController: typeCombo material, 通路/階段 part and 設置/撤去 radio buttons.',
     'port': 'Three material cards with the system passage art; the part and place/remove stay in the task, which names the material.'},
    {'id': 'P9-10-A06', 'topic': 'Ground cover and fences',
     'source': 'LandController: groupBox of source groups and an indexSelector within the group; the fence selector lists every style and the remover.',
     'port': 'Ground cover is one card per source group (8 cards, 48 numbered choices) with price and art; fences are 17 cards including the '
             'remover. A card opens the land task on ground cover or fences; trading and bulldozing stay in the task.'},
    {'id': 'P9-10-A07', 'topic': 'Roads',
     'source': 'RoadController lists the road styles and draws RoadContribution.previewPattern samples.',
     'port': 'Three road cards with their lane group and description; the three preview patterns are inline buttons that change only the art.'},
    {'id': 'P9-10-A08', 'topic': 'Train purchase',
     'source': 'TrainTradingDialog: company/type tree, train list, length combo box and quantity.',
     'port': 'The Trains panel purchase page keeps its cards with company/type filters and search, and the details add the plugin line of the '
             'shared attribution beside the train\'s own author. Formation length stays a list of only the permitted lengths (up to 71, too '
             'many for inline buttons). The browsed train, its length, search and filters are kept in local shell state, so closing the panel '
             'or switching pages keeps them. Quantity and the quote stay on the page.'},
    {'id': 'P9-10-A09', 'topic': 'Generic structure selector',
     'source': 'MultiSelectorController (GenericStructureContribution): type combo/list, design, direction, colour and second-colour index '
               'selectors with ランダム switches, a height box, a detail button (categories and maximum population) and preview click to randomize.',
     'port': 'Bundled content registers only the hidden null child as a generic structure, so P7-12 maps the selector to the ordinary City '
             'buildings category: cards for names, numbered variants for designs and baked orientations, the half-voxel side and front '
             'buttons on the card, the task height, and a Random design switch that picks a random design of the chosen card on a card click and '
             'after each accepted placement. No bundled definition has a second colour, so no colour control is shown. Details are always on '
             'the card; population is the city inspector\'s.'},
    {'id': 'P9-10-A10', 'topic': 'Local choices',
     'source': 'Each dialog keeps its selection while it stays open.',
     'port': 'Choices, per-category search, the platform direction, road preview pattern, Random design and the train-purchase choices are '
             'local shell state for the page: kept across tool switches, peer updates and closing the catalog, never saved or shared.'},
]
CATALOG_FINDINGS = [
    {'id': 'P9-10-F001', 'finding': 'The halfvoxel ControllerForm side/direction/colour selectors were task dropdowns after P7-12 although the '
                                    'catalog card already offered the front direction; P9-10 moves the side choice onto the card too and leaves '
                                    'the task with a summary, so a choice is made in one place.'},
]
CATALOG_ROWS = {
    'MAN-E05': ('closed', [], 'Railway keeps its tools; speed limits, poles, the four special rails, platforms and passages, roads, ground '
                              'cover, fences and the special structures all choose from the shared catalog; the empty road accessory and car '
                              'extensions keep their P7-24 disclosure.'),
    'MAN-T10': ('closed', [], 'Building construction: every family\'s choices browse, search and select in the catalog with art and attribution, '
                              'and placement stays in each task.'),
    'DEV-A07': ('partial', ['P9-11', 'P9-12'], 'Catalog families complete in EN/JA; the category tree (P9-11) and the colour-test and '
                                               'inspector residue (P9-12) remain.'),
}


def build_catalog(review):
    compiled = [(re.compile(p), d) for p, d in CATALOG_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-10' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-10 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': CATALOG_DESTINATIONS[match[1]][0]})
    unused = [CATALOG_RULES[i][0] for i in range(len(CATALOG_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-10']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step.get('residueActions', 0), 'closure': step['closureActions']}:
        raise ValueError(f'P9-10 denominators changed: {counts}')
    if sorted(CATALOG_ROWS) != sorted(step['rows']):
        raise ValueError('P9-10 rows differ from the review')
    if [t for t in review['texts'] if t.get('consumer') == 'P9-10']:
        raise ValueError('P9-10 consumer texts changed')
    families = {f['id']: f for f in review['selectorFamilies']}
    if sorted(CATALOG_FAMILIES) != sorted(step['selectorFamilies']) or sorted(families) != sorted(CATALOG_FAMILIES):
        raise ValueError('P9-10 selector families differ from the review')
    for binding, (_, witnesses) in CATALOG_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    model = (ROOT / UI / 'lib/building-catalog.ts').read_text(encoding='utf-8')
    rows = []
    for family, (category, choices, task, component, present, retired) in CATALOG_FAMILIES.items():
        if families[family]['component'] != 'web/src/' + component:
            raise ValueError('Selector family moved: ' + family)
        if category not in ('city', 'trains panel') and f"id: '{category}'" not in model:
            raise ValueError('Catalog category missing: ' + category)
        source = (ROOT / UI / component).read_text(encoding='utf-8')
        if retired and retired in source:
            raise ValueError(f'{family} still has its dropdown: {retired}')
        if present not in source:
            raise ValueError(f'{family} is not on the catalog: {present}')
        rows.append({'family': family, 'source': families[family]['source'], 'control': families[family]['control'],
                     'category': category, 'choices': choices, 'task': task, 'component': 'web/src/' + component})
    storage = (ROOT / UI / 'lib/shell-model.ts').read_text(encoding='utf-8')
    if 'localStorage' in storage or 'trainCatalog' not in storage or 'cityRandomDesign: false' not in storage:
        raise ValueError('Catalog choices are not local shell state, Random design off by default')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'All eleven remaining selector families choose from the shared catalog (nine new categories, the half-voxel side and '
                         'front on the City buildings card, train purchase on the Trains panel) with search, art, attribution and local '
                         'retained choices; the generic selector\'s Random design is a catalog switch. No simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(CATALOG_ROWS), 'selectorFamilies': len(CATALOG_FAMILIES), 'categories': len(re.findall(r"\{ id: '\w+', label: '\w+' \}", model.split('export const catalogCategories = [')[1].split('] as const;')[0]))},
        'decisions': [],
        'families': rows,
        'adaptations': CATALOG_ADAPTATIONS,
        'findings': CATALOG_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in CATALOG_ROWS.items()],
        'texts': [],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in CATALOG_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-11: category tree and generic navigation -----------------------------------------------------
CATEGORY_DOC = 'doc/web-parity-workflow-categories.md'
TREE_CORE = [UI + 'CatalogTree.svelte', UI + 'BuildingCatalog.svelte', UI + 'lib/building-catalog.ts', UI + 'lib/shell-model.ts',
             UI + 'App.svelte', UT + 'category-tree.test.ts', BR + 'category-tree.spec.ts', CATEGORY_DOC]
TREE_DESTINATIONS = {
    'tree': ('CategoryTreeWnd categoryTree (建物類別一覧 docking content) → the Building catalog\'s Category tree (role tree): ExAV\'s menu '
             'bar (Railway, Road, Construction), the 13 catalog categories in menu order, and City buildings\' XML group/subgroup and '
             'ground cover\'s LandController groups below them in source order, each node naming its matching cards; View → 建物類別一覧 '
             'opens the catalog with the tree shown and its selected node focused (P9-11-A01, P9-11-A02)',
             TREE_CORE + [UI + 'lib/game-ui.ts', BR + 'city-building.spec.ts', BR + 'building-catalog.spec.ts']),
    'select': ('categoryTree_AfterSelect → OnNodeSelected → MultiSelectorController.SetCategoryEntries (the node and its subcategories) → '
               'choosing a node shows the cards of that category, source group or subgroup; arrow keys select as a TreeView does, '
               'menu-group nodes only expand (P9-11-A03)', TREE_CORE + [BR + 'catalog-families.spec.ts']),
    'showAll': ('checkBox1 全表示 (checked by default) and checkBox1_CheckedChanged (BuildCategories / EraseBlankNodes) → the tree\'s Show '
                'all switch, on by default; off hides every node without cards matching the search and keeps the selected path (P9-11-A04)',
                TREE_CORE),
}
_TREE = r'plugins/jp\.co\.tripod\.chiname\.lib\.generic/CategoryTreeWnd\.cs:'
TREE_RULES = [
    (rf'^surface:{_TREE}control:this\.categoryTree = ', 'tree'),
    (rf'^surface:{_TREE}delegate:new System\.Windows\.Forms\.TreeViewEventHandler\(this\.categoryTree_AfterSelect\)', 'select'),
    (rf'^(ui:{_TREE}\d+:this\.checkBox1:|surface:{_TREE}(control:this\.checkBox1 = |delegate:new System\.EventHandler\(this\.checkBox1_CheckedChanged\)))', 'showAll'),
]
TREE_ADAPTATIONS = [
    {'id': 'P9-11-A01', 'topic': 'The category tree navigates the catalog (OWNER-CATEGORY-TREE-2026-12-08)',
     'source': 'View → 建物類別一覧 toggles the docked CategoryTreeWnd: 全表示 and a TreeView of the 252 StructCategory nodes plus 未分類, '
               'whose selection fills the 建物総合 generic selector. MultiSelectorController.create calls ShowForm, which finds the menu item by '
               'its exact Japanese label.',
     'port': 'Owner direction 8 December: the tree replaces the catalog\'s flat Category list and P7-12\'s City group/subgroup lists. Its top '
             'level is ExAV\'s menu bar (Railway, Road, Construction); below it the 13 catalog categories in menu order; below City buildings '
             'the XML <group> values and the half-voxel <subgroup>, below Ground cover the LandController groups, each in source order '
             '(first appearance), an empty value being the localized Not specified node. Node identities are the category id and source '
             'strings, never labels (EXAV-ACTION-011); labels follow the locale. The Category disclosure shows the selected path; View → '
             'Building catalog (the 建物類別一覧 contribution) opens the catalog with the tree shown and its selected node focused.'},
    {'id': 'P9-11-A02', 'topic': 'The 建物類別 taxonomy stays source-only for bundled content',
     'source': 'CategoryTree.xml declares 252 categories (20/126/106 at three levels). The only GenericStructure in bundled content is the '
               'hidden null-contrib (category byid ffffffff → the −1 hidden category), so every tree node and 未分類 are empty.',
     'port': 'The taxonomy keeps its P7-12 disposition: retained in prepared source with its ids, names, icons and byid/byname/hide data, '
             'no membership invented for ordinary buildings, no empty nodes shown. It gains runtime only when optional generic structures '
             'load (optional V2 content, P10).'},
    {'id': 'P9-11-A03', 'topic': 'Selection and keyboard',
     'source': 'A WinForms TreeView selects on arrow keys (AfterSelect); SetCategoryEntries lists a node\'s entries and its subcategories\'.',
     'port': 'The WAI-ARIA tree pattern with a roving tab stop: Up/Down/Home/End move, Right expands or enters, Left collapses or leaves, '
             'Enter/Space choose. Selection follows focus on category, group and subgroup nodes; menu-group nodes only expand. A node shows '
             'the cards of its own choices and its children\'s. Choosing a node never changes a task\'s choice or command.'},
    {'id': 'P9-11-A04', 'topic': 'Show all (全表示)',
     'source': 'checkBox1 is checked by default; unchecking runs EraseBlankNodes, which removes every node without entries and without '
               'non-blank children, the selected one included; checking rebuilds the tree.',
     'port': 'Show all is on by default. Off, nodes with no cards matching the category\'s search are hidden, but the selected node and its '
             'ancestors stay (finding P9-11-F002). Every node shows its number of matching cards, a port addition.'},
    {'id': 'P9-11-A05', 'topic': 'Search and the current choice',
     'source': 'CategoryTreeWnd has no search and no notion of the selector\'s current choice.',
     'port': 'The per-category search (P7-12/P9-10) also updates the node counts. The node holding the current choice is marked and its '
             'ancestors expanded. When a task opens its category and the selected node hides the current choice, the node widens to the whole '
             'category; choosing a node yourself never does.'},
    {'id': 'P9-11-A06', 'topic': 'Narrow layout',
     'source': 'A docking window beside the map.',
     'port': 'A disclosure inside the catalog sheet. On a phone, opening the tree expands the sheet, and choosing a leaf by touch or mouse '
             'closes the tree so the node\'s cards show; the selected node scrolls into view when the tree opens.'},
    {'id': 'P9-11-A07', 'topic': 'Local state',
     'source': 'CategoryTreeWnd keeps its selection while the window exists.',
     'port': 'The node chosen below each category and Show all are local shell state for the page: kept across categories, tool switches, '
             'closing the catalog and locale changes; never saved or shared.'},
]
TREE_FINDINGS = [
    {'id': 'P9-11-F001', 'finding': 'StructCategory takes its parent from the id (idnum >> 8), not from the XML nesting: 製油所 (2151) is nested '
                                    'under 化学工場 (2150) but is a child of 工場 (21), and 別荘 (412090) is nested under 宿泊 (41) but is a child '
                                    'of 特殊宿泊施設 (4120). Recorded for the optional-content consumer of the taxonomy.'},
    {'id': 'P9-11-F002', 'finding': 'EraseBlankNodes also removes the selected node, leaving the selector on no category until another is '
                                    'chosen, and re-checking 全表示 rebuilds the tree without restoring the selection. The port keeps the '
                                    'selected path.'},
]
TREE_ROWS = {
    'DEV-P35': ('closed', [], 'The building taxonomy\'s 252 categories keep their source ids, names and icons as retained metadata with no '
                              'bundled membership (P9-11-A02); the article\'s behavioural descriptions stay proposals. The catalog tree '
                              'navigates the delivered categories and source groups in EN/JA (OWNER-CATEGORY-TREE-2026-12-08).'),
    'DEV-A07': ('partial', ['P9-12'], 'Category data reconciled: the catalog tree carries City buildings\' actual group/subgroup values, '
                                      'computerCannotBuild stays Manual placement only and the generic null child stays hidden; the colour-test '
                                      'and inspector residue (P9-12) remain.'),
}


def category_taxonomy():
    """Re-derive the P9-11-A02/F001 facts from the prepared source and catalog."""
    import xml.etree.ElementTree as ET
    raw = (ROOT / 'content/bundled-v2/source/trunk/plugins/jp.co.tripod.chiname.lib.generic/CategoryTree.xml').read_bytes()
    tree = ET.fromstring(raw.decode('cp932').split('?>', 1)[1])
    levels, nested = {}, {}

    def walk(node, depth, parent):
        for child in node.findall('category'):
            levels[depth] = levels.get(depth, 0) + 1
            nested[child.get('id')] = (parent, child.findtext('name'))
            walk(child, depth + 1, child.get('id'))
    walk(tree, 0, None)
    by_id = {int(k, 16): k for k in nested}
    moved = sorted(f'{name} ({k})' for k, (parent, name) in nested.items()
                   if int(k, 16) >> 8 and by_id.get(int(k, 16) >> 8) != parent)
    catalog = json.loads((ROOT / 'web/public/content/bundled-v2/catalog.json').read_bytes())
    generic = [c for c in catalog['contributions'] if c['type'] == 'GenericStructure']
    members = [cat.get('attributes', {}) for c in generic for s in c['declaration']['children'] if s['tag'] == 'structure'
               for cat in s['children'] if cat['tag'] == 'category']
    return {'categories': len(nested), 'levels': [levels[d] for d in sorted(levels)], 'idParentDiffersFromNesting': moved,
            'bundledGenericStructures': [c['id'] for c in generic], 'bundledMemberships': members}


def build_categories(review):
    compiled = [(re.compile(p), d) for p, d in TREE_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-11' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-11 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': TREE_DESTINATIONS[match[1]][0]})
    unused = [TREE_RULES[i][0] for i in range(len(TREE_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-11']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step.get('residueActions', 0), 'closure': step['closureActions']}:
        raise ValueError(f'P9-11 denominators changed: {counts}')
    if sorted(TREE_ROWS) != sorted(step['rows']):
        raise ValueError('P9-11 rows differ from the review')
    if [t for t in review['texts'] if t.get('consumer') == 'P9-11']:
        raise ValueError('P9-11 consumer texts changed')
    for binding, (_, witnesses) in TREE_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    taxonomy = category_taxonomy()
    if (taxonomy['categories'], taxonomy['levels']) != (252, [20, 126, 106]):
        raise ValueError(f'CategoryTree drift: {taxonomy["categories"]} {taxonomy["levels"]}')
    if taxonomy['bundledGenericStructures'] != ['null-contrib'] or taxonomy['bundledMemberships'] != [{'byid': 'ffffffff'}]:
        raise ValueError('A bundled generic structure now belongs to a category; the taxonomy is no longer empty')
    if taxonomy['idParentDiffersFromNesting'] != ['別荘 (412090)', '製油所 (2151)']:
        raise ValueError(f'P9-11-F001 drift: {taxonomy["idParentDiffersFromNesting"]}')
    model = (ROOT / UI / 'lib/building-catalog.ts').read_text(encoding='utf-8')
    catalog = (ROOT / UI / 'BuildingCatalog.svelte').read_text(encoding='utf-8')
    tree = (ROOT / UI / 'CatalogTree.svelte').read_text(encoding='utf-8')
    shell = (ROOT / UI / 'lib/shell-model.ts').read_text(encoding='utf-8')
    if 'export const catalogMenuGroups' not in model or "categories: ['city', 'ground', 'fence', 'structure']" not in model:
        raise ValueError('The tree no longer follows the menu bar')
    if '<select aria-label={text.catalogCategory}' in catalog or 'citySourceGroup' in catalog:
        raise ValueError('The catalog still has its Category or source-group dropdown')
    if 'role="tree"' not in tree or 'role="treeitem"' not in tree or 'aria-selected' not in tree:
        raise ValueError('The category tree is not an accessible tree')
    if 'localStorage' in shell or 'catalogShowAll:true' not in shell.replace(' ', '') or 'catalogFilters:emptyCatalogFilters()' not in shell.replace(' ', ''):
        raise ValueError('The tree node and Show all are not local shell state, Show all on by default')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'The Building catalog\'s Category tree (CategoryTreeWnd) navigates the menu groups, the 13 categories and City '
                         'buildings\' / ground cover\'s source groups in EN/JA with keyboard, touch, search counts, Show all and the current '
                         'choice; the 252-category taxonomy stays source-only for bundled content. No simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(TREE_ROWS), 'taxonomyCategories': taxonomy['categories']},
        'decisions': [{'id': 'OWNER-CATEGORY-TREE-2026-12-08', 'disposition': 'Catalog tree: menu groups → catalog categories → source groups; '
                       'the 252-category taxonomy source-only for bundled content', 'adaptation': 'P9-11-A01'}],
        'taxonomy': taxonomy,
        'adaptations': TREE_ADAPTATIONS,
        'findings': TREE_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in TREE_ROWS.items()],
        'texts': [],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in TREE_DESTINATIONS.items()},
        'actions': actions,
    }


INSPECTOR_DOC = 'doc/web-parity-workflow-inspectors.md'
INSPECTOR_SPEC = BR + 'inspectors.spec.ts'
INSPECTOR_CORE = [UI + 'App.svelte', UI + 'MapView.svelte', UT + 'inspectors.test.ts', INSPECTOR_SPEC, INSPECTOR_DOC]
INSPECTOR_DESTINATIONS = {
    'station-click': ('Station.onClick (StationPropertyDialog: name OK/Cancel, Remove, Information) → in Inspect, a click on a station opens '
                      'its inspector: confirmed name, name draft Apply/Cancel, Remove, the station information and controllers (P6-08/P6-23, '
                      'P9-12-A04)', INSPECTOR_CORE + [UI + 'StationInformation.svelte', BR + 'station-information.spec.ts']),
    'station-right-click': ('Station.onRightClick (StationInformationWindow) → in Inspect, a right click on a station opens its inspector '
                            'scrolled to Station information, which takes focus (P9-12-A01)',
                            INSPECTOR_CORE + [UI + 'StationInformation.svelte']),
    'platform-click': ('Platform.onClick via the FatPlatform/ThinPlatform voxels (PlatformPropertyDialog) → in Inspect, a click on a '
                       'platform opens its properties: name, host station, bell, left/right, Apply/Cancel and Remove (P6, P9-12-A04)',
                       INSPECTOR_CORE + [UI + 'PlatformProperties.svelte', UI + 'lib/platform-properties.ts', BR + 'platform-properties.spec.ts']),
    'platform-right-click': ('Platform.onRightClick (empty) and the FatPlatform/ThinPlatform voxels\' onRightClick (false) → a right click on '
                             'a platform does nothing (P9-12-A01)', INSPECTOR_CORE),
    'station-list': ('StationList (駅一覧 docking content: sorted ListBox, refreshed on onNewWorld, OnStationConstruction and station '
                     'changes; double-click moves the active map) → View → Station list: the sorted list with stable ids, live '
                     'renames/additions/removals, cleared on world replacement, Move to station on double-click or button, Station '
                     'properties and the selected station\'s information (P6-23, P9-12-A05)',
                     [UI + 'StationList.svelte', UI + 'lib/station-information.ts', UI + 'lib/game-ui.ts', UI + 'App.svelte',
                      BR + 'station-information.spec.ts', INSPECTOR_DOC]),
    'road-extension-menu': ('RoadAccessory/DummyCars MenuContributionImpl (Road → アクセサリ(&A)... / 自動車(&A)...) → Construction ▾ → Road → '
                            'Road construction, whose task card holds the Road accessories and cars disclosure (P9-12-A06, P9-03-A14)', INSPECTOR_CORE + [UI + 'lib/game-ui.ts', UI + 'TrackControls.svelte', UI + 'RoadExtensions.svelte']),
    'road-extension-form': ('RoadAccessory/DummyCars ControllerForm (type list, 設置/撤去 radios, colour selector) over empty bundled catalogs → '
                            'recorded disposition: the disclosure reports both catalogs None installed and offers no control (P7-24, '
                            'EXAV-ACTION-010, P9-12-A06)', [UI + 'RoadExtensions.svelte', UI + 'lib/road-extensions.ts',
                                                           BR + 'road-topology.spec.ts', 'doc/web-parity-road-extensions.md']),
}
_RAIL = r'core/world/rail/'
_CLICK = r':input-hook:public (override bool|void) onClick\(\):'
_RIGHT = r':input-hook:public (override bool|void) onRightClick\(\):'
_ROADX = r'plugins/jp\.co\.tripod\.chiname\.lib/src/(RoadAccessory|DummyCars)/'
INSPECTOR_RULES = [
    (rf'^surface:{_RAIL}Station\.cs{_CLICK}', 'station-click'),
    (rf'^surface:{_RAIL}Station\.cs{_RIGHT}', 'station-right-click'),
    (rf'^surface:{_RAIL}(Fat|Thin)?Platform\.cs{_CLICK}', 'platform-click'),
    (rf'^surface:{_RAIL}(Fat|Thin)?Platform\.cs{_RIGHT}', 'platform-right-click'),
    (r'^surface:plugins/jp\.sourceforge\.freetrain-exav\.plugin\.tools\.stationlist/src/StationList\.cs:', 'station-list'),
    (rf'^(ui|surface):{_ROADX}MenuContributionImpl\.cs:', 'road-extension-menu'),
    (rf'^(ui|surface):{_ROADX}ControllerForm\.cs:', 'road-extension-form'),
]
INSPECTOR_ADAPTATIONS = [
    {'id': 'P9-12-A01', 'topic': 'Right click on the map',
     'source': 'With no controller, MapView passes a right click to each voxel down the clicked column (heightCutHeight to 0) until one '
               'returns true. Only Station.onRightClick does: it opens a StationInformationWindow. Platform.onRightClick is empty and the '
               'platform voxels, Traffic, roads, structures, half voxels and the stadium all return false.',
     'port': 'In Inspect, a right click (secondary button without a drag pan, P9-06-A03) on a station opens its inspector scrolled to '
             'Station information, which takes focus; on any other object it does nothing. The port picks the object drawn under the '
             'pointer (the left-click pick), so an object drawn over a station keeps the click instead of passing it down the column. '
             'The context menu stays suppressed. A tap or click opens the same inspector, information included, and the Station list\'s '
             'Station properties is the keyboard route.'},
    {'id': 'P9-12-A02', 'topic': 'Land value readout',
     'source': 'View → 地価の検査 activates LandValueInspector, a controller window reading カーソルを移動して地価を表示. Each mouse move writes '
               '地価：<World.landValue[loc]> to the status bar for the ground under the cursor (GroundDisambiguator).',
     'port': 'View → Land value inspection opens a Land value inspection panel with the same hint. Moving the pointer over the map shows '
             'the pointed ground location and its current land value (with its ownership, as the inspector shows it) in the panel, '
             'because the port retired its status line for the news ticker (OWNER-MESSAGE-TICKER-2026-12-08), which keeps a history. '
             'The value is the authoritative land query the inspector already uses (P7-06/P7-15); a reply for an earlier location '
             'is never shown beside a newer one. Available to every role; in worlds without land values the panel says so.'},
    {'id': 'P9-12-A03', 'topic': 'Land value by click or tap',
     'source': 'LandValueInspector reports only on mouse move; AbstractControllerImpl ignores clicks.',
     'port': 'While the panel is open, a click or tap on the map also reports the pointed ground, so touch screens can inspect land '
             'values; it never selects an object or runs a task. Closing the panel (Close, Escape or the menu item) ends the '
             'inspection. The pointed location is page state, cleared with the world.'},
    {'id': 'P9-12-A04', 'topic': 'Property dialogs become inspector panels',
     'source': 'Station.onClick and Platform.onClick open the modal StationPropertyDialog / PlatformPropertyDialog (ShowDialog); clicks '
               'reach voxels only when no controller is active.',
     'port': 'The non-modal inspector panel with Apply/Cancel drafts and the unsaved-draft guard (P6-08, P6 platform properties); a '
             'click in Inspect, the port\'s no-controller state, opens it. Panels never pause shared time. The inspector also shows '
             'the station information that StationPropertyDialog\'s Information button opened.'},
    {'id': 'P9-12-A05', 'topic': 'Station list',
     'source': 'A docked ListBox of names (Sorted), matched to stations through a parallel sorted list of name + GetHashCode() strings; '
               'double-click moves every active map view to the station.',
     'port': 'View → Station list (P6-23): names with stable ids, sorted by localized name then id, keyboard selection, Move to station '
             'on double-click or by button, Station properties and the selected station\'s information. One map view per page '
             '(P9-D007). Findings P9-12-F001 and P9-12-F002.'},
    {'id': 'P9-12-A06', 'topic': 'Road accessory and car menu items',
     'source': 'Road → アクセサリ(&A)... and 自動車(&A)... open ControllerForms over the bundled catalogs, which are empty: the type list is '
               'empty, the car form disables everything but 撤去, and 撤去 in the accessory form throws on its null builder (P7-24).',
     'port': 'Construction ▾ → Road → Road construction holds the Road accessories and cars disclosure; the two items fold into it '
             '(owner direction 9 December, P9-03-A14). It reports None installed for both and has no control, so the source crash cannot '
             'be reached. Optional definitions stay EXTRA-06.'},
]
INSPECTOR_FINDINGS = [
    {'id': 'P9-12-F001', 'finding': 'StationList.StationListBox_DoubleClick indexes stationHashList with SelectedIndex without a check. A '
                                    'double-click on an empty list, or below the items with nothing selected, reads index −1 and throws '
                                    'ArgumentOutOfRangeException. The port disables Move without a selection.'},
    {'id': 'P9-12-F002', 'finding': 'StationList.onNewWorld calls registHandlers again, which adds onStationConstruction to the static '
                                    'StationCollection.OnStationConstruction event once more on each new world without removing the '
                                    'old subscription; Dispose removes one. Each later station construction refreshes the list once per '
                                    'world loaded. Harmless repeated redraws; the port derives the list from the current read.'},
]
INSPECTOR_FIXES = [
    {'id': 'P9-12-X01', 'topic': 'EN inspector "Owner" wrap (P7 acceptance, P8 hand-off)',
     'fix': '.panel-body sets overflow-wrap: anywhere, so a details label could shrink to a split word ("Owne r"). Details labels now '
            'break only between words (.details dt { overflow-wrap: normal; }).', 'files': [UI + 'style.css', INSPECTOR_SPEC]},
]
INSPECTOR_ROWS = {
    'MAN-A13': ('closed', [], 'Station data and lists: Inspect click and right click open the station inspector and its information, the '
                              'platform inspector reaches the host station\'s information, and View → Station list lists, moves to and '
                              'inspects stations with stable ids (P6-23); train framing and tracking closed by P9-07; report periods, '
                              'histories, genre settings and rollover by P8-06/P8-07; land-value inspection by the Land value panel.'),
    'MAN-A20': ('closed', [], 'Bank, stocks, subsidiaries, land trading and development tuning are delivered through their source consumers '
                              '(P7-15/P7-28/P8); appearance modes by P9-05; the empty road accessory and car shells are reached from '
                              'their Road menu items and disposed (P7-24, P9-12-A06). The balance sheet stays the P8-21 computed view.'),
    'MAN-E03': ('closed', [], 'View lists the station list (駅一覧 → Station list) beside the reports, holdings, bankbook, catalog, tuning, '
                              'bank, pole and tracking items; station information is the inspector and its right click; multiple map '
                              'windows are one view (P9-D007).'),
    'MAN-W10': ('closed', [], 'The land-value report is View → Land value inspection: the pointed ground\'s current land value, by hover, '
                              'click or tap (P9-12-A02/A03); sales report tabs and train information were closed by P8-06 and P9-07.'),
    'DEV-A07': ('closed', [], 'Category data reconciled in the P9-11 tree; computerCannotBuild stays Manual placement only and the generic '
                              'null child hidden; the colour test is reachable from View → 色試験列車 (Color-test train settings, P5-25 '
                              'runtime, P9-03 menu); city inspectors show each definition\'s author and plugin. DEV-D06 proposals keep '
                              'no gameplay credit.'),
}
INSPECTOR_TEXTS = {
    'AssemblyInfo.cs': 'Assembly metadata attributes (title, company, version, GUID): technical, never shown; P9-15 classifies them.',
    'StationList.cs': 'this.Text = "駅一覧" is the Station list panel title (stationList: Station list / 駅一覧); the designer Name values and '
                      'the name + GetHashCode() lookup strings are internal and never shown.',
    'StationListPlugIn.cs': 'The spare, unregistered StationListPlugIn menu caption (P0-03 source-only); the dockingContent manifest name is '
                            'the route.',
}


def build_inspectors(review):
    compiled = [(re.compile(p), d) for p, d in INSPECTOR_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-12' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-12 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': INSPECTOR_DESTINATIONS[match[1]][0]})
    unused = [INSPECTOR_RULES[i][0] for i in range(len(INSPECTOR_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-12']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step.get('residueActions', 0), 'closure': step['closureActions']}:
        raise ValueError(f'P9-12 denominators changed: {counts}')
    if sorted(INSPECTOR_ROWS) != sorted(step['rows']):
        raise ValueError('P9-12 rows differ from the review')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-12']
    if sum(t['count'] for t in texts) != step['consumerTexts'] or sorted({t['path'].rsplit('/', 1)[1] for t in texts}) != sorted(INSPECTOR_TEXTS):
        raise ValueError('P9-12 consumer texts changed')
    for binding, (_, witnesses) in INSPECTOR_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    source = {name: (ROOT / UI / name).read_text(encoding='utf-8')
              for name in ('lib/game-ui.ts', 'MapView.svelte', 'App.svelte', 'style.css', 'LandValueInspection.svelte', 'TrackControls.svelte')}
    if "panel('core/world/development/LandValueInspectorPlugin.cs', 'menuLandValue', 'landValue')" not in source['lib/game-ui.ts']:
        raise ValueError('View → Land value inspection no longer opens its panel')
    # P9-03-A14: アクセサリ folds into Road construction, which holds the disclosure.
    # STRETCH-ROAD-CARS (16 Dec 2026): 自動車 opens the Cars task, as DummyCars opens its form.
    if ("tool(['core/framework/MainWindow.cs#road', 'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs'], 'roadTask', 'road')"
            not in source['lib/game-ui.ts']):
        raise ValueError('The RoadAccessory item no longer folds into Road construction')
    if "tool('plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs', 'roadCarTask', 'car')" not in source['lib/game-ui.ts']:
        raise ValueError('Road → 自動車 no longer opens the Cars task')
    if "{#if infrastructure==='road'}<RoadExtensions locale={view.locale}/>{/if}" not in source['TrackControls.svelte']:
        raise ValueError('Road construction no longer shows the extensions disclosure')
    if 'event.button === 2' not in source['MapView.svelte'] or "tool === 'inspect' && !landProbe" not in source['MapView.svelte']:
        raise ValueError('Inspect no longer dispatches the right click')
    if "if (selection?.kind === 'station') select(selection, true);" not in source['App.svelte']:
        raise ValueError('A right click no longer opens only a station\'s information')
    if '.details dt { overflow-wrap: normal; }' not in source['style.css']:
        raise ValueError('Details labels may split words again (EN "Owner" wrap)')
    if 'localStorage' in source['LandValueInspection.svelte'] or "pickLocation(p, { kind: 'ground' })" not in source['MapView.svelte']:
        raise ValueError('The land value probe must pick ground and stay page state')
    profile = json.loads((ROOT / UI / 'generated/city-profile.json').read_bytes())
    extensions = {e['sourceType']: len(e['definitions']) for e in profile['roadExtensions']}
    if extensions['roadAccessory'] != 0 or extensions['DummyCar'] < 1:
        raise ValueError(f'Road extension catalogs changed: {extensions}')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Station and platform click inspectors, the station right click (Station information), View → Station list, '
                         'View → Land value inspection with its pointed-location readout, and the Road accessory/car menu items on their '
                         'empty disclosure; the EN inspector label wrap fixed. No simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(INSPECTOR_ROWS), 'consumerTexts': step['consumerTexts']},
        'roadExtensions': extensions,
        'adaptations': INSPECTOR_ADAPTATIONS,
        'findings': INSPECTOR_FINDINGS,
        'fixes': INSPECTOR_FIXES,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in INSPECTOR_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': INSPECTOR_TEXTS[t['path'].rsplit('/', 1)[1]], 'step': t['step']}
                  for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in INSPECTOR_DESTINATIONS.items()},
        'actions': actions,
    }


DIAGNOSTICS_DOC = 'doc/web-parity-workflow-diagnostics.md'
DIAGNOSTICS_SPEC = BR + 'content-diagnostics.spec.ts'
DIAG_LIB = UI + 'lib/content-diagnostics.ts'
DIAG_CORE = [UI + 'lib/game-ui.ts', UI + 'App.svelte', DIAG_LIB, UT + 'content-diagnostics.test.ts', DIAGNOSTICS_SPEC, DIAGNOSTICS_DOC]
ABOUT_HTML = 'content/bundled-v2/source/trunk/core/res/about.html'
README_FTEXAV = 'content/bundled-v2/source/trunk/doc/readme_ftexav.txt'
SAVE_CODEC = 'src/FreeTrain.Online.Persistence/SaveCodec.cs'
DIAGNOSTICS_DESTINATIONS = {
    'plugin-list-menu': ('File → プラグイン一覧(&P)... (menuItem_listPlugins, addDialogExecuteHandler(PluginListDialog)) → Game ▾ → File → Installed '
                         'plugins opens the installed content dialog (P9-13-A01)', DIAG_CORE + [UI + 'InstalledContent.svelte', BR + 'menus.spec.ts']),
    'plugin-list': ('PluginListDialog (インストールされているプラグイン: a ListView of every loaded plugin, filled on Load, closed by OK) → the '
                    'Installed plugins dialog: the content sets with their identity and notices, then one row per plugin with name, author, '
                    'Ver., contact, plugin and content set, plus its dependencies; OK and Escape close it (P9-13-A01–A03)',
                    DIAG_CORE + [UI + 'InstalledContent.svelte', UI + 'DecisionModal.svelte', UI + 'generated/plugin-manifests.json',
                                 'web/scripts/generate-contracts.mjs', BR + 'optional-content.spec.ts']),
    'plugin-sort': ('PluginListDialog.list_ColumnClick (ListViewItemComparer: the same column flips the order, another sorts ascending) → '
                    'each column heading is a sort button with aria-sort (P9-13-A01)', DIAG_CORE + [UI + 'InstalledContent.svelte']),
    'about-menu': ('Help → FreeTrain Ex Avについて(&A)... (menuItem_About, AboutDialog.show) → Game ▾ → Help → About FreeTrain Online '
                   '(P9-13-A04)', DIAG_CORE + [UI + 'AboutDialog.svelte', BR + 'menus.spec.ts']),
    'about-ok': ('AboutDialog OK (okButton_Click → Close) → About\'s OK, Escape or the backdrop-free dialog close; focus returns to the '
                 'menu launcher (P9-13-A04)', DIAG_CORE + [UI + 'AboutDialog.svelte', UI + 'DecisionModal.svelte']),
    'about-selection': ('about.html <body onselect> cancels text selection → About\'s text is selectable, so the identity can be copied '
                        '(P9-13-A05)', DIAG_CORE + [UI + 'AboutDialog.svelte']),
    'about-holders': ('about.html mailto: links on the three copyright holders → the holder names, without mail links (P9-13-A05)',
                      DIAG_CORE + [UI + 'AboutDialog.svelte', ABOUT_HTML]),
    'about-links': ('about.html homepage links (kohsuke.org, sourceforge.jp freetrain and freetrain-exav; <base target="_blank">) → kohsuke.org '
                    'as a link opening a new tab; the two dead sourceforge.jp homepages are plain text, not links (P9-13-A05/A06)', DIAG_CORE + [UI + 'AboutDialog.svelte', ABOUT_HTML]),
    'about-library': ('about.html Magic UI Library link (the native docking/menu library) → not shown: the port does not use it; its '
                      'third-party notices are in License (P9-13-A05)', DIAG_CORE + [UI + 'AboutDialog.svelte', UI + 'LicenseDialog.svelte']),
    'links': ('UrlLinkLabel.OnLinkClicked (Process.Start on the link URL) → credit, license, About and notice links open in a new tab '
              'with rel="noopener noreferrer" (P9-13-A06)', DIAG_CORE + [UI + 'AboutDialog.svelte', UI + 'CreditsDialog.svelte',
                                                                     UI + 'LicenseDialog.svelte', UI + 'InstalledContent.svelte']),
    'surface-allocation': ('ConfigDialog comboSurfaceAlloc (DirectDraw surface placement auto/video/system) → recorded native-only '
                           'disposition beside About: no browser control and no VRAM figure (P9-D006, P9-13-A07)',
                           [UI + 'AboutDialog.svelte', DIAGNOSTICS_DOC, 'doc/parity/economy-delivery.json']),
}
_HTML = r'^surface:core/res/about\.html:html:'
DIAGNOSTICS_RULES = [
    (r'^(command:core/framework/MainWindow\.cs:menuItem_listPlugins|surface:core/framework/MainWindow\.cs:control:this\.menuItem_listPlugins =)',
     'plugin-list-menu'),
    (r'^(command:core/framework/MainWindow\.cs:menuItem_About|surface:core/framework/MainWindow\.cs:control:this\.menuItem_About =)', 'about-menu'),
    (r'^surface:core/framework/plugin/PluginListDialog\.cs:delegate:new System\.Windows\.Forms\.ColumnClickEventHandler', 'plugin-sort'),
    (r'^surface:core/framework/plugin/PluginListDialog\.cs:', 'plugin-list'),
    (r'^(ui|surface):core/framework/AboutDialog\.cs:', 'about-ok'),
    (_HTML + r'0$', 'about-selection'),
    (_HTML + r'[135]$', 'about-holders'),
    (_HTML + r'[246]$', 'about-links'),
    (_HTML + r'7$', 'about-library'),
    (r'^surface:lib/Controls/src/UrlLinkLabel\.cs:', 'links'),
    (r'^surface:core/framework/ConfigDialog\.cs:control:this\.comboSurfaceAlloc =', 'surface-allocation'),
]
# about.html surfaces in discovery order (scripts/parity_actions.py): what each index must be.
ABOUT_SURFACES = {0: 'onselect', 1: 'mailto:kk@kohsuke.org', 2: 'http://www.kohsuke.org/freetrain/', 3: 'mailto:c477@users.sourceforge.jp',
                  4: 'http://sourceforge.jp/projects/freetrain/', 5: 'mailto:riorio@users.sourceforge.jp',
                  6: 'http://sourceforge.jp/projects/freetrain-exav/', 7: 'http://www.dotnetmagic.com/'}
DIAGNOSTICS_ADAPTATIONS = [
    {'id': 'P9-13-A01', 'topic': 'Installed plugins',
     'source': 'File → プラグイン一覧 opens PluginListDialog: a ListView of Core.plugins with 名前, 製作者, Ver., 連絡先, プラグイン名 and '
               'プラグインディレクトリ, sorted on column 0 at open; a column click sorts by it, the same column again reverses (String.Compare).',
     'port': 'Game → File → Installed plugins opens a dialog with one row per plugin: Name, Author, Ver., Contact, Plugin and Content set, '
             'plus Requires (the declared dependencies, system included). The directory becomes the content set: a browser never sees '
             'server paths. Column headings are sort buttons with aria-sort, with the source\'s same-column toggle; ties keep load order. '
             'Names and authors use the reviewed English overlay in English (P2); a missing <version> is empty, as in the source; the '
             'contact is text, as in the ListView. Every role can open it; it is page state and never pauses shared time.'},
    {'id': 'P9-13-A02', 'topic': 'Content sets',
     'source': 'One plugin directory; the list says nothing about which files or versions make up the installation.',
     'port': 'The dialog first lists the content sets the server selected: the bundled set (exav-stable-bundled 2, ExAV 2.1.1.12 at the '
             'pinned revision, its catalog hash and its four notices) and each enabled optional set (id, version, profile, source revision, '
             'catalog hash, notices). Base-only servers say so. The two owner-excluded ExAV plugins (the debug window and the A4 memorial BGM) '
             'are named below the list.'},
    {'id': 'P9-13-A03', 'topic': 'Optional plugins',
     'source': 'Additional plugin directories load at startup and appear in the same list.',
     'port': 'An optional set\'s plugins are listed from its catalog, fetched again and checked against the hash the server pinned. Their '
             'text is shown as declared (no overlay). Optional credits stay in Help (P2).'},
    {'id': 'P9-13-A04', 'topic': 'About (P9-D006, MAN-M07)',
     'source': 'AboutDialog shows about.html, the file version, DirectDraw\'s free/total video memory with a bar and the display mode; OK closes.',
     'port': 'Game → Help → About FreeTrain Online shows the build, protocol, save format, the world\'s rules and required content, the '
             'bundled and enabled optional content and the enabled content set as selectable text, the LGPL notice, and Credits and License '
             'buttons; the connect dialog opens the same About with the build lines only. No video memory, surface or display-mode '
             'figure exists in a browser, and none is invented.'},
    {'id': 'P9-13-A05', 'topic': 'about.html',
     'source': 'Three copyright lines (FreeTrain, FreeTrainEx, FreeTrainEx-Av) with mailto links on the holders and homepage links, a '
               'free-software sentence naming the Magic UI Library, three product icons, and onselect cancelling text selection.',
     'port': 'The three lines keep their holders and years, and FreeTrain\'s homepage; the FreeTrainEx and FreeTrainEx-Av homepages on '
             'sourceforge.jp no longer resolve and are shown as plain text, not links. Each copyright line appears once, between the readme\'s LGPL preamble and '
             'notice; the notice\'s Free Software Foundation postal address is dropped. The holders\' '
             'historical mail addresses are not linked. The Magic UI sentence is dropped because the port does not use that library; its '
             'own third-party notices are in License. The three icons are shown beside their lines, converted to PNG, and FreeTrain Online\'s line '
             'carries the port\'s own icon. The text is selectable.'},
    {'id': 'P9-13-A06', 'topic': 'Links',
     'source': 'UrlLinkLabel.OnLinkClicked and about.html\'s <base target="_blank"> open links in the default browser.',
     'port': 'Credit, license, About and notice links open a new tab with rel="noopener noreferrer"; the game keeps running.'},
    {'id': 'P9-13-A07', 'topic': 'Surface allocation',
     'source': 'ConfigDialog\'s comboSurfaceAlloc chooses DirectDraw offscreen surface placement (auto/video/system).',
     'port': 'Native-only (P9-D006): no browser control. The disposition is recorded beside About; P9-14 maps the remaining ConfigDialog.'},
    {'id': 'P9-13-A08', 'topic': 'Rejected saves (MAN-A21, MAN-O10)',
     'source': 'Opening a save whose plugins are missing or changed fails during deserialization; the wiki explains plugin dependencies.',
     'port': 'When the server rejects an uploaded save as incompatible, before anything is replaced, the Saves panel reads the file\'s '
             'head (save format, world rules, required packs) and lists each required pack as installed, missing, another version or '
             'another catalog, with what to do. Nothing is imported or converted (P10), and the current world is unchanged.'},
]
DIAGNOSTICS_FINDINGS = [
    {'id': 'P9-13-F001', 'finding': 'Plugin.loadFailSafe reads <version> into a local but calls the four-argument constructor, which sets '
                                    '_version = ""; a plugin that failed to load always shows an empty Ver. (and the 不明 default is lost). '
                                    'The port has no partially loaded plugin: startup fails closed (P2-03).'},
    {'id': 'P9-13-F002', 'finding': 'The source names the ExAV project four ways: about.html "FreeTrainEx Aver Project", readme_ftexav.txt '
                                    '"FreeTrainEx-Aver Project", the menu item "FreeTrain Ex Av" and the dialog title "About FreeTrain EX Av". '
                                    'The port keeps each where it appears: About follows about.html, License follows readme_ftexav.txt.'},
]
DIAGNOSTICS_ROWS = {
    'MAN-A21': ('partial', ['P9-HELP', 'P10'], 'A rejected upload is diagnosed before replacement: the save\'s format, rules and required packs '
                                               'against this server, with the current world and file unchanged (P9-13-A08). The help text is '
                                               'P9-HELP; importing other formats is P10.'),
    'MAN-D05': ('closed', [], 'Content and error diagnosis delivered: the installed content dialog, About\'s identity and the P9-08 error '
                              'report. Debug tools, external music and Windows setup stay excluded; the bundled music plays as rendered '
                              'recordings (BGM, 15 December).'),
    'MAN-E13': ('partial', ['P9-HELP'], 'Engine, rules, pack and save identities are shown in About and the installed content dialog, and a '
                                        'rejected save names the identity it needs. The compatibility explanation is P9-HELP.'),
    'MAN-E14': ('closed', [], 'Content, version and error diagnosis: installed content, About, rejected-save guidance and the error report. '
                              'World replacement is atomic (P2/P10 persistence) and empty catalog controls are safe (P9-12).'),
    'MAN-M01': ('partial', ['P10'], 'File → Installed plugins is delivered beside New world, Save and restore and Leave game; the MRU list '
                                    'stays with P10.'),
    'MAN-M07': ('partial', ['P9-HELP'], 'Help → About with the portable VRAM disposition (P9-D006); Credits and License retained. Extending the '
                                        'online help is P9-HELP.'),
    'MAN-O10': ('partial', ['P9-HELP'], 'Required content identities and versions are listed, and a mismatched save is diagnosed before '
                                        'replacement with the input and world preserved. The troubleshooting text is P9-HELP.'),
    'MAN-O11': ('closed', [], 'Bug reports get the build and content identity from About\'s selectable text and the P9-08 error report; no '
                              'submission site.'),
    'MAN-O14': ('partial', ['P9-HELP'], 'Pack and dependency facts are visible in the installed content dialog (sets, plugins, dependencies, '
                                        'notices). The acquisition and authoring guidance is P9-HELP.'),
    'MAN-O15': ('closed', [], 'Attribution reconciled: About keeps about.html\'s holders, years and homepages; Credits names the original '
                              'author and contributors; About carries the readme\'s LGPL preamble and notice; License carries COPYING.txt and third-party notices; '
                              'each content set lists its notices. Checked by the record and content-diagnostics.test.ts.'),
    'MAN-W12': ('partial', ['P9-HELP'], 'Incompatible saves are explained and operation failures reported (P9-08); the help text is P9-HELP.'),
    'DEV-P27': ('closed', [], 'Each plugin is listed by its directory id with its manifest metadata and declared dependencies (system '
                              'implicit), inside the set that carries it, with per-set notices; no hot loading.'),
    'DEV-A08': ('partial', ['P9-HELP', 'P10', 'P11'], 'Stable ids, dependencies, pack identities and per-set notices are shown to players; the '
                                                       'operator and authoring documents are P9-HELP/P10/P11.'),
}
DIAGNOSTICS_TEXTS = {
    'AboutDialog.cs': 'VRAM空き容量： and 画面モード： are not shown (P9-D006); Version： is About\'s Version (aboutBuild); &OK is OK; the title '
                      'About FreeTrain EX Av becomes About FreeTrain Online (menuAbout); designer names and Navigate arguments are technical.',
    'Contribution.cs': 'Contribution loader literals and its "コントリビューション…" diagnostic: technical; the port loads content in preparation.',
    'DynamicContributionFactory.cs': 'XML selector literals of the contribution loader: technical.',
    'FixedClassContributionFactory.cs': 'XML selector literal of the contribution loader: technical.',
    'Plugin.cs': 'Manifest element names (title, homepage, author, version, depend), Debug.WriteLine traces and loader exceptions such as '
                 'プラグイン{0}に必要なプラグイン{1}がみつかりません: technical or diagnostic; the port\'s startup fails closed naming the manifest (P2-03).',
    'PluginListDialog.cs': 'The title インストールされているプラグイン (installedPluginsTitle), the six column headers (pluginColumn*), &OK, the '
                           'designer "test" placeholder row cleared on Load, and designer names.',
    'PluginSerializationBinder.cs': 'Trace.WriteLine diagnostics of save deserialization: technical.',
    'PluginUtil.cs': 'Manifest selector literals and FormatException messages of the loader: technical or diagnostic.',
    'XmlUtil.cs': 'XmlException/FormatException messages of the manifest parser: diagnostic.',
    'about.html': 'The three copyright lines and homepages; the free-software sentence is carried by the LGPL notice (licenseFreeSoftware) '
                  'and the Magic UI sentence is not shown (P9-13-A05).',
}


def build_diagnostics(review):
    compiled = [(re.compile(p), d) for p, d in DIAGNOSTICS_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-13' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-13 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': DIAGNOSTICS_DESTINATIONS[match[1]][0]})
    unused = [DIAGNOSTICS_RULES[i][0] for i in range(len(DIAGNOSTICS_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-13']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step['residueActions'], 'closure': step['closureActions']}:
        raise ValueError(f'P9-13 denominators changed: {counts}')
    if sorted(DIAGNOSTICS_ROWS) != sorted(step['rows']):
        raise ValueError('P9-13 rows differ from the review')
    texts = [t for t in review['texts'] if t.get('consumer') == 'P9-13']
    if sum(t['count'] for t in texts) != step['consumerTexts'] or sorted({t['path'].rsplit('/', 1)[1] for t in texts}) != sorted(DIAGNOSTICS_TEXTS):
        raise ValueError('P9-13 consumer texts changed')
    for binding, (_, witnesses) in DIAGNOSTICS_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    # about.html: each discovered surface is what its rule assumes, and About keeps every homepage.
    html = (ROOT / ABOUT_HTML).read_text(encoding='utf-8')
    surfaces = [m[0] for m in re.finditer(r'(?:href|onselect)="[^"]*"', html)]
    if len(surfaces) != len(ABOUT_SURFACES) or any(not surfaces[i].split('=', 1)[1].strip('"').startswith(v) and not surfaces[i].startswith(v)
                                                    for i, v in ABOUT_SURFACES.items()):
        raise ValueError('about.html surfaces changed')
    source = {name: (ROOT / UI / name).read_text(encoding='utf-8')
              for name in ('lib/game-ui.ts', 'App.svelte', 'lib/content-diagnostics.ts', 'lib/app-identity.ts', 'AboutDialog.svelte',
                           'InstalledContent.svelte', 'LicenseDialog.svelte', 'SaveControls.svelte')}
    lineage = re.findall(r"\{ product: '([^']+)', holder: '([^']+)', since: (\d+), url: '([^']+)' \}", source['lib/content-diagnostics.ts'])
    expected = [(p, h, y, u) for p, h, y, u in re.findall(r'FONT-SIZE: 10pt">\s*(\S+)\s*</div>\s*<div align="right">\s*&copy;Copyright by '
                                                           r'<a href="mailto:[^"]+">([^<]+)</a> et al,\s*(\d+)-\s*</div>\s*<div align="right">\s*'
                                                           r'<a href="([^"]+)">', html)]
    if not lineage or lineage != expected:
        raise ValueError(f'About lineage differs from about.html: {lineage} != {expected}')
    # About shows each copyright line once (the lineage); readme_ftexav.txt's holders and years must be among them.
    readme = (ROOT / README_FTEXAV).read_bytes().decode('cp932')
    squash = lambda s: s.replace(' ', '').replace('-', '').lower()
    for year, holder in (('2005', 'C477'), ('2008', 'FreeTrainEx-Aver Project')):
        if f'Copyright (C) {year} - , {holder} et al.' not in readme or not any(y == year and squash(h) == squash(holder) for _, h, y, _ in lineage):
            raise ValueError(f'About lineage differs from readme_ftexav.txt for {holder}')
    saved = re.search(r'public const int Version = (\d+);', (ROOT / SAVE_CODEC).read_text(encoding='utf-8'))[1]
    if f'export const saveFormatVersion = {saved};' not in source['lib/app-identity.ts']:
        raise ValueError('About\'s save format differs from SaveCodec.Version')
    for needle, what in (("{ sources: ['menuItem_listPlugins'], labelKey: 'menuInstalledPlugins', target: { kind: 'plugins' } }", 'File → Installed plugins'),
                         ("{ sources: ['menuItem_About'], labelKey: 'menuAbout', target: { kind: 'about' } }", 'Help → About')):
        if needle not in source['lib/game-ui.ts']:
            raise ValueError(f'{what} no longer has its menu item')
    if "infoDialog = target.kind;" not in source['App.svelte'] or 'installed={installedPacks(enabledPacks)}' not in source['App.svelte']:
        raise ValueError('The menu items no longer open their dialogs, or the Saves panel lost the installed packs')
    if 'nextPluginSort(sort, column)' not in source['InstalledContent.svelte'] or 'aria-sort=' not in source['InstalledContent.svelte']:
        raise ValueError('Plugin columns no longer sort')
    if any(w in source['AboutDialog.svelte'] for w in ('VRAM', 'deviceMemory', 'WEBGL_debug_renderer_info')):
        raise ValueError('About must not report a video memory figure (P9-D006)')
    if any('localStorage' in source[f] for f in ('AboutDialog.svelte', 'InstalledContent.svelte')):
        raise ValueError('About and Installed plugins must stay page state')
    if "if(feedback==='incompatibleSave')await explain(file);" not in source['SaveControls.svelte']:
        raise ValueError('A rejected upload is no longer explained')
    manifests = read(UI + 'generated/plugin-manifests.json')
    catalog = json.loads((ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json').read_bytes())
    # The pinned ExAV manifests plus the port-original plugins (STRETCH-ROAD-CARS).
    if (len(manifests['plugins']), len(manifests['excluded'])) != (catalog['counts']['manifests'] + catalog['original']['counts']['plugins'], catalog['counts']['excluded']) or \
            sorted(p['id'] for p in manifests['plugins'] if p['id'] not in {e['id'] for e in manifests['excluded']}) != sorted(catalog['pluginOrder']):
        raise ValueError('Plugin manifests differ from the bundled catalog')
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Game → File → Installed plugins (content sets and every plugin, sortable), Game → Help → About FreeTrain Online '
                         '(build, protocol, save format and content identity; no VRAM), and rejected-save guidance in the Saves panel. '
                         'No simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(DIAGNOSTICS_ROWS), 'consumerTexts': step['consumerTexts'], 'bundledPlugins': len(catalog['pluginOrder']),
                   'manifests': len(manifests['plugins']), 'excludedPlugins': len(manifests['excluded'])},
        'decisions': step['decisions'],
        'saveFormat': int(saved),
        'lineage': [{'product': p, 'holder': h, 'since': int(y), 'url': u} for p, h, y, u in lineage],
        'aboutSurfaces': [{'index': i, 'expression': s} for i, s in enumerate(surfaces)],
        'adaptations': DIAGNOSTICS_ADAPTATIONS,
        'findings': DIAGNOSTICS_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in DIAGNOSTICS_ROWS.items()],
        'texts': [{'path': t['path'], 'count': t['count'], 'disposition': DIAGNOSTICS_TEXTS[t['path'].rsplit('/', 1)[1]], 'step': t['step']}
                  for t in texts],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in DIAGNOSTICS_DESTINATIONS.items()},
        'actions': actions,
    }


# ---- P9-14: settings and options closure ---------------------------------------------------------------
SETTINGS_DOC = 'doc/web-parity-workflow-settings.md'
SETTINGS_SPEC = BR + 'settings-options.spec.ts'
SETTINGS_CORE = [UI + 'lib/game-ui.ts', UI + 'App.svelte', UI + 'MapView.svelte', UI + 'lib/preference-storage.svelte.ts',
                 UT + 'settings-options.test.ts', SETTINGS_SPEC, SETTINGS_DOC]
LABELS = [UI + 'lib/name-labels.ts', UI + 'lib/station-labels.ts', UI + 'lib/train-information.ts', UI + 'lib/map-renderer.ts']
SETTINGS_DESTINATIONS = {
    'station-names': ('ConfigDialog 全般 drawStationNames 駅の名前を画面に表示 (GlobalOptions.drawStationNames, default on) → View → Station '
                      'names → Show station names, local per browser (P9-14-A01)', SETTINGS_CORE + LABELS),
    'train-names': ('ConfigDialog 全般 drawTrainNames 列車名を画面に表示 (GlobalOptions.drawTrainNames, default off) → View → Train names → '
                    'Show train names, local per browser (P9-14-A01)', SETTINGS_CORE + LABELS),
    'poles': ('ConfigDialog 全般 drawElectlicPoles 架線柱を画面に表示 (GlobalOptions.drawElectlicPoles, default on; the electric-pole plugin\'s '
              'View item toggles the same option) → View → Show electric poles, now kept per browser (P9-14-A01)',
              SETTINGS_CORE + [UI + 'lib/railway-display.ts', UI + 'lib/railway-renderer.ts']),
    'fonts': ('ConfigDialog フォント tab: 駅名フォント変更 / 列車名フォント変更 open a FontDialog (8–16 pt, colour, no vertical fonts) and the black '
              'sample label shows the result → each View name group\'s font, size (pt, 8–16) and colour with the black sample '
              '(P9-14-A02, P9-14-F001)', SETTINGS_CORE + LABELS),
    'tabs': ('ConfigDialog optionTabControl: 全般 (messages, names, poles, drawing range, trees, surface allocation), 破産 (bankruptcy), '
             'フォント (name fonts) → the Settings panel (game messages, bankruptcy) and the View panel (names, fonts, poles, trees), '
             'one section per source group; drawing range is not ported (P9-14-A05, P9-06-A07)', SETTINGS_CORE + [UI + 'MessageSettings.svelte', UI + 'BankruptcySettings.svelte']),
    'cancel': ('ConfigDialog ｷｬﾝｾﾙ(&C) (DialogResult.Cancel, the form\'s CancelButton) → no Cancel: every local choice applies and is kept at '
               'once, the shared bankruptcy rule applies on choice, and Close/Escape leave the panel (P9-14-A03)',
               SETTINGS_CORE + [UI + 'PanelFrame.svelte']),
    'menu': ('ツール → オプション(&O)... (menuItem_option, addDialogExecuteHandler(ConfigDialog)) → Game ▾ → Settings → Settings opens the '
             'Settings panel; View sits beside it (P9-03-A10)', SETTINGS_CORE + [BR + 'menus.spec.ts']),
}
_CFG = r'core/framework/ConfigDialog\.cs'
SETTINGS_RULES = [
    (rf'^surface:{_CFG}:control:this\.drawStationNames =', 'station-names'),
    (rf'^surface:{_CFG}:control:this\.drawTrainNames =', 'train-names'),
    (rf'^surface:{_CFG}:control:this\.drawElectlicPoles =', 'poles'),
    (rf'^(ui|surface):{_CFG}:(\d+:this\.fontselect(Train|Station):Click|control:this\.(fontselect(Train|Station)|fontDialog(Station|Train)) =|'
     rf'delegate:new System\.EventHandler\(this\.fontselect(Train|Station)_Click\))', 'fonts'),
    (rf'^surface:{_CFG}:control:this\.optionTabControl =', 'tabs'),
    (rf'^surface:{_CFG}:(control:this\.buttonCancel =|dialog-result:this\.buttonCancel\.DialogResult)', 'cancel'),
    (r'^surface:core/framework/MainWindow\.cs:control:this\.menuItem_option =', 'menu'),
]
# Every GlobalOptions field and World.viewOptions.nightSpriteMode in the P9-02 options fixtures (keyed by field), with its
# port binding: (owner step, panel, scope, storage key, port default module and object, port field, expected port default).
# Scopes: local (this browser only), world-rule (shared, Owner applies, saved with the world), native-only, retired.
SETTINGS_OPTIONS = {
    'showErrorMessageBox': ('P9-08', 'settings', 'local', 'freetrain-online.messages.v1', ('lib/messages.ts', 'defaultMessagePreferences'), 'style', 'ticker'),
    'messageDisplayTime': ('P9-08', None, 'retired', None, None, None, None),
    'enableSoundEffect': ('P9-09', 'sound', 'local', 'freetrain-online.sound.v1', ('lib/sound-effects.ts', 'defaultSoundPreferences'), 'effects', True),
    'drawBoundingBox': ('P9-06', None, 'retired', None, None, None, None),
    'hideTrees': ('P9-06', 'view', 'local', 'freetrain-online.map-view.v1', ('lib/map-view-options.ts', 'defaultMapViewOptions'), 'hideTrees', False),
    'surfaceAlloc': ('P9-13', None, 'native-only', None, None, None, None),
    'drawStationNames': ('P9-14', 'view', 'local', 'freetrain-online.station-labels.v2', ('lib/station-labels.ts', 'defaultStationLabels'), 'visible', True),
    'fontstringStationNames': ('P9-14', 'view', 'local', 'freetrain-online.station-labels.v2', ('lib/station-labels.ts', 'defaultStationLabels'), 'font,size', ['sans-serif', 10]),
    'colorvalueStationNames': ('P9-14', 'view', 'local', 'freetrain-online.station-labels.v2', ('lib/station-labels.ts', 'defaultStationLabels'), 'color', '#ffffff'),
    'drawTrainNames': ('P9-14', 'view', 'local', 'freetrain-online.train-labels.v2', ('lib/train-information.ts', 'defaultTrainLabels'), 'visible', False),
    'fontstringTrainNames': ('P9-14', 'view', 'local', 'freetrain-online.train-labels.v2', ('lib/train-information.ts', 'defaultTrainLabels'), 'font,size', ['sans-serif', 8]),
    'colorvalueTrainNames': ('P9-14', 'view', 'local', 'freetrain-online.train-labels.v2', ('lib/train-information.ts', 'defaultTrainLabels'), 'color', '#ffff00'),
    'drawElectlicPoles': ('P9-14', 'view', 'local', 'freetrain-online.railway-display.v1', ('lib/railway-display.ts', 'defaultRailwayDisplay'), 'poles', True),
    'bunkruptMessageFlag': ('P8-08', None, 'retired', None, None, None, None),
    'liquidPlusAtBunkrupt': ('P8-08', 'settings', 'world-rule', None, ('lib/bankruptcy.ts', 'defaultBankruptcyIncrement'), None, '10000000000'),
    'devParams': ('P7-28', 'development', 'world-rule', 'freetrain.developmentPreset.v1', None, None, None),
    'nightSpriteMode': ('P9-05', 'view', 'local', 'freetrain-online.appearance.v1', ('lib/appearance.ts', 'defaultAppearanceChoice'), 'dayNight', 'followClock'),
}
SETTINGS_OPTION_NOTES = {
    'showErrorMessageBox': 'Settings → Game message display; the P9-02 adapted default "timed" is the news ticker (OWNER-MESSAGE-TICKER-2026-12-08).',
    'messageDisplayTime': 'Retired with the status line (P9-08-A08); the P9-02 range cases remain the source record.',
    'enableSoundEffect': 'Game → Settings → Music & sound → Play sound effects (P9-D010; owner direction 15 December 2026); ExAV has no '
                         'ConfigDialog control for it.',
    'drawBoundingBox': 'Owner direction 14 December (P9-06-A07): the debug outline no longer matched ExAV\'s with the overscanned terrain buffer, so the switch is gone.',
    'hideTrees': 'View → Show trees, presented inverted (P9-D009).',
    'surfaceAlloc': 'DirectDraw offscreen-surface placement has no browser counterpart (P9-D006); no control.',
    'fontstringStationNames': 'MS P Gothic → sans serif; 10 pt kept in points (P9-14-A02).',
    'colorvalueStationNames': 'RGB kept; the zero alpha byte is corrected to opaque (P9-14-F001).',
    'fontstringTrainNames': 'MS P Gothic → sans serif; 8 pt kept in points (P9-14-A02).',
    'colorvalueTrainNames': 'RGB kept; the zero alpha byte is corrected to opaque (P9-14-F001).',
    'bunkruptMessageFlag': 'Owner direction 8 December (P8-08): every rescue always reaches the news ticker, so the check box is gone.',
    'liquidPlusAtBunkrupt': 'Settings → Bankruptcy: a shared world rule, Owner applies, others read it (P8-08).',
    'devParams': 'Game → Settings → City growth parameters keeps the eleven values per world (Owner applies); Save/Load settings use this '
                 'browser\'s preset (P7-28).',
    'nightSpriteMode': 'World-serialized in ExAV; local by owner direction (OWNER-APPEARANCE-2026-12-06, P9-D003).',
}
# FontDialog designer values (ConfigDialog.cs InitializeComponent, fontDialogStation/fontDialogTrain): not in the P9-02 excerpts.
FONT_DIALOG = {'MinSize': 8, 'MaxSize': 16, 'ShowColor': True, 'AllowVerticalFonts': False, 'FontMustExist': True}
FONT_FAMILIES = {'ＭＳ Ｐゴシック': 'sans-serif'}
# Every storage key the client writes, by owner: the options panels report a refused write through recordPreferenceWrite;
# the others report their own (genre editor, development preset) or are not options.
SETTINGS_STORAGE = {
    'freetrain-online.ui.v1': ('settings', 'scheme', 'App.svelte', 'Colour scheme (port)'),
    'freetrain-online.locale': ('settings', 'locale', 'App.svelte', 'Language (port)'),
    'freetrain-online.messages.v1': ('settings', 'messages', 'App.svelte', 'Game message display (P9-08)'),
    'freetrain-online.sound.v1': ('sound', 'sound', 'App.svelte', 'Sound effects switch (P9-09) and volume (owner direction 15 December 2026)'),
    'freetrain-online.music.v1': ('sound', 'music', 'App.svelte', 'Music None/Ambient/track and volume (BGM, owner decision 15 December 2026)'),
    'freetrain-online.station-labels.v2': ('view', 'station-labels', 'MapView.svelte', 'Station names (P9-14)'),
    'freetrain-online.train-labels.v2': ('view', 'train-labels', 'MapView.svelte', 'Train names (P9-14)'),
    'freetrain-online.railway-display.v1': ('view', 'railway-display', 'MapView.svelte', 'Electric poles and speed limits (P9-14)'),
    'freetrain-online.map-view.v1': ('view', 'map-view', 'MapView.svelte', 'Trees (P9-06) and the frame meter'),
    'freetrain-online.minimap.v1': ('view', 'minimap', 'MapView.svelte', 'Minimap (P9-07)'),
    'freetrain-online.appearance.v1': ('view', 'appearance', 'MapView.svelte', 'Day/night and season (P9-05)'),
    'freetrain-online.station-labels.v1': ('legacy', None, 'lib/station-labels.ts', 'Read once for migration; never written'),
    'freetrain-online.train-labels.v1': ('legacy', None, 'lib/train-information.ts', 'Read once for migration; never written'),
    'freetrain-online.accounts.summary.v1': ('own', None, 'AccountSummary.svelte', 'Report genres (P8); accountGenresSaveFailed'),
    'freetrain-online.accounts.days.v1': ('own', None, 'AccountSummary.svelte', 'Report genres (P8); accountGenresSaveFailed'),
    'freetrain-online.accounts.months.v1': ('own', None, 'AccountSummary.svelte', 'Report genres (P8); accountGenresSaveFailed'),
    'freetrain.developmentPreset.v1': ('own', None, 'DevelopmentSettings.svelte', 'Development preset (P7-28); developmentPresetFailed'),
    'freetrain-online.dev.v1': ('developer', None, 'lib/dev-mode.ts',
                                'Developer flag that shows typed coordinates and Preview/Check in construction dialogs '
                                '(owner direction 15 December 2026); read only, set by hand or by the browser fixtures, not an option'),
    'freetrain.world.rail.tattc.': ('data', None, 'lib/fleet-rule-nrbf.ts', 'Fleet rule file type name, not an option'),
    'freetrain-online-save.json': ('data', None, 'SaveControls.svelte', 'Download file name, not storage'),
}
# The port's other Settings/View controls, with no ConfigDialog source: who owns them.
SETTINGS_PORT = [
    {'control': 'Colour scheme', 'panel': 'settings', 'scope': 'local', 'owner': 'P1 UX'},
    {'control': 'Language', 'panel': 'settings', 'scope': 'local', 'owner': 'P1 UX (also in the session gate)'},
    {'control': 'Departure bell preview', 'panel': 'settings', 'scope': 'page', 'owner': 'P5 departure bells'},
    {'control': 'Show news ticker', 'panel': 'settings', 'scope': 'local', 'owner': 'P9-08 (OWNER-NEWS-TICKER-2026-12-08)'},
    {'control': 'Color-test train settings', 'panel': 'settings', 'scope': 'world-rule (Apply) / page', 'owner': 'P5-25 (ColorConfigCommand)'},
    {'control': 'Height cut', 'panel': 'view', 'scope': 'page', 'owner': 'P9-06'},
    {'control': 'Show speed limits', 'panel': 'view', 'scope': 'local', 'owner': 'P9-14-A06 (port addition)'},
    {'control': 'Show minimap', 'panel': 'view', 'scope': 'local', 'owner': 'P9-07'},
    {'control': 'Day/night, Season', 'panel': 'view', 'scope': 'local', 'owner': 'P9-05'},
    {'control': 'Train information and tracking', 'panel': 'view', 'scope': 'page', 'owner': 'P9-07'},
]
SETTINGS_ADAPTATIONS = [
    {'id': 'P9-14-A01', 'topic': 'Application options become per-browser preferences',
     'source': 'GlobalOptions is one XML file per Windows user, written by ConfigDialog OK (opts.save()); every option is presentation '
               'except the bankruptcy amount and devParams.',
     'port': 'Each presentation option is a local preference in this browser (localStorage), read with a per-field fallback to the source '
             'default and never sent to the server or saved with the world. Every role has them, Observers included. Electric poles were '
             'session-only before P9-14 and are now kept as well.'},
    {'id': 'P9-14-A02', 'topic': 'Name fonts (FontDialog)',
     'source': '駅名フォント変更 / 列車名フォント変更 open a Windows FontDialog over installed fonts, 8–16 pt, with style, effects and colour; '
               'defaults ＭＳ Ｐゴシック 10 pt (stations) and 8 pt (trains).',
     'port': 'Each View name group has a family (Sans serif, Serif or Monospace: browsers have no portable list of installed fonts), a size '
             'in points limited to 8–16 as the FontDialog, and a colour. Defaults: sans serif 10 pt and 8 pt (MS P Gothic is a sans serif). '
             'No bold, italic, underline or strikeout. The earlier CSS-pixel record (8–32 px, default 12) is read once: visibility, family '
             'and colour carry over and the size returns to the source default.'},
    {'id': 'P9-14-A03', 'topic': 'No OK or Cancel',
     'source': 'OK writes every control into GlobalOptions and saves the file; ｷｬﾝｾﾙ (and Escape, the CancelButton) discards the edits.',
     'port': 'Settings and View are panels, not modal dialogs: each local choice applies to the map and is kept at once, as the P9-08 '
             'message choice, so there is nothing to cancel. Close and Escape leave the panel. The bankruptcy amount is applied on choice '
             'against the amount shown (P8-08).'},
    {'id': 'P9-14-A04', 'topic': 'Storage failure',
     'source': 'No failure path: PersistentOptions.save writes the file.',
     'port': 'When the browser refuses a write (storage blocked or full), the choice still applies until the page is reloaded and the panel '
             'holding it shows an alert, as the report genre editor does (accountGenresSaveFailed). A later successful write clears it.'},
    {'id': 'P9-14-A05', 'topic': 'Tabs',
     'source': 'optionTabControl with 全般, 破産 and フォント.',
     'port': 'One scrolling panel per destination instead of tabs: Settings holds Game message display and Bankruptcy; View holds poles '
             'and trees, then Station names and Train names, each with its font controls and a black sample '
             '(駅名サンプル / 列車名サンプル), as the フォント tab\'s sample labels.'},
    {'id': 'P9-14-A06', 'topic': 'Speed-limit signs (port addition)',
     'source': 'ExAV always draws speed-limit signs; there is no option.',
     'port': 'The View switch the port added for them is kept per browser beside the poles, default on.'},
]
SETTINGS_FINDINGS = [
    {'id': 'P9-14-F001', 'finding': 'GlobalOptions stores colorvalueStationNames 0x00ffffff and colorvalueTrainNames 0x00ffff00: the alpha byte is '
                                    'zero, and FontOptions.load uses Color.FromArgb, which keeps it. ExAV\'s default name brushes are therefore '
                                    'fully transparent and only the black shadow is drawn, until a colour is picked in the FontDialog (opaque). '
                                    'FontOptions\' own field initializers are Color.White and Color.Yellow. The port draws opaque white and '
                                    'yellow (an obvious defect; code comment in name-labels.ts).'},
]
SETTINGS_ROWS = {
    'MAN-A15': ('closed', [], 'Every ConfigDialog option is bound: game messages (P9-08), names and fonts (P9-14), poles (P9-14), trees '
                              '(P9-06), drawing ranges retired (P9-06-A07), bankruptcy (P8-08), surface allocation native-only (P9-D006); sound effects are the '
                              'Music & sound switch (P9-09).'),
    'MAN-M06': ('closed', [], 'Options → the Settings and View panels with every option bound, local per browser with a storage-failure '
                              'alert; Settings → Music & sound (owner direction 15 December 2026) holds the local music choice, the '
                              'sound-effect switch and both volumes.'),
}


def ts_object(path, name):
    """The literal default object (or string) assigned to `name` in a TypeScript module, as JSON."""
    text = (ROOT / UI / path).read_text(encoding='utf-8')
    m = re.search(rf'\b{re.escape(name)}\s*(?::[^=]+)?=\s*(\{{[^}}]*\}}|\'[^\']*\')', text)
    if not m:
        raise ValueError(f'No default {name} in {path}')
    literal = re.sub(r'([{,]\s*)(\w+)\s*:', r'\1"\2":', m[1].replace("'", '"'))
    return json.loads(literal)


def option_port_default(field, source):
    """The port default each fixture source default implies."""
    if field.startswith('fontstring'):
        family, size = source.rsplit(', ', 1)
        return [FONT_FAMILIES[family], int(size.removesuffix('pt'))]
    if field.startswith('colorvalue'):
        return f'#{source & 0xffffff:06x}'
    if field == 'liquidPlusAtBunkrupt':
        return str(source)
    return source


def build_settings(review, fixtures):
    compiled = [(re.compile(p), d) for p, d in SETTINGS_RULES]
    used, actions = set(), []
    for action in review['actions']:
        if action.get('step') != 'P9-14' or action['disposition'] not in ('p9-residue', 'p9-closure'):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-14 action: ' + action['id'])
        used.add(match[0])
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': SETTINGS_DESTINATIONS[match[1]][0]})
    unused = [SETTINGS_RULES[i][0] for i in range(len(SETTINGS_RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-14']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions), 'closure': sum(a['disposition'] == 'p9-closure' for a in actions)}
    if counts != {'residue': step.get('residueActions', 0), 'closure': step['closureActions']}:
        raise ValueError(f'P9-14 denominators changed: {counts}')
    if sorted(SETTINGS_ROWS) != sorted(step['rows']):
        raise ValueError('P9-14 rows differ from the review')
    if sorted(step['decisions']) != ['P9-D005', 'P9-D006'] or [t for t in review['texts'] if t.get('consumer') == 'P9-14']:
        raise ValueError('P9-14 decisions or consumer texts changed')
    for binding, (_, witnesses) in SETTINGS_DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')
    # The whole ConfigDialog: every core ConfigDialog action (and the menu item) is delivered or bound by a delivered P9 step.
    delivered = {'P9-06', 'P9-08', 'P9-13', 'P9-14'}
    dialog = []
    for action in review['actions']:
        local = action['id'][len(M):]
        if not re.search(r'(ui|surface):core/framework/ConfigDialog\.cs:', local):
            continue
        owner = action.get('step') or action.get('owner')
        if action['disposition'] != 'delivered' and action.get('step') not in delivered:
            raise ValueError('ConfigDialog action not bound: ' + action['id'])
        dialog.append({'id': action['id'], 'owner': owner})
    # Every option fixture field maps; each port default equals what the fixture's source default implies.
    cases = [c for c in fixtures['groups']['options']['cases']]
    fields = {c['input']['field'] for c in cases}
    if fields != set(SETTINGS_OPTIONS):
        raise ValueError(f'Option fields differ from the P9-02 fixtures: {sorted(fields ^ set(SETTINGS_OPTIONS))}')
    options = []
    for field, (owner, panel, scope, key, module, port_field, expected) in SETTINGS_OPTIONS.items():
        case = next(c for c in cases if c['input']['field'] == field and 'stored' not in c['input'])
        source = case['expected']['source']
        if case['owner'] != owner and not (case['owner'] == 'P9-14' and owner == 'P9-14'):
            raise ValueError(f'Option owner differs from the fixture: {field}')
        if module:
            value = ts_object(*module)
            got = value if port_field is None else [value[f] for f in port_field.split(',')] if ',' in port_field else value[port_field]
            if got != expected:
                raise ValueError(f'Port default differs for {field}: {got!r} != {expected!r}')
            adapted = case['expected'].get('adapted')
            implied = ('ticker' if adapted['default'] == 'timed' else adapted['default']) if field == 'showErrorMessageBox' else \
                'followClock' if field == 'nightSpriteMode' else option_port_default(field, source['default'])
            if implied != expected:
                raise ValueError(f'Port default for {field} differs from the fixture: {expected!r} != {implied!r}')
        if key is not None:
            owner_file = (ROOT / UI / module[0]).read_text(encoding='utf-8') if module else (ROOT / UI / 'lib/city-settings.ts').read_text(encoding='utf-8')
            if key not in owner_file:
                raise ValueError(f'Storage key {key} is not the module\'s for {field}')
        entry = {'field': field, 'fixture': case['id'], 'sourceDefault': source['default'], 'sourceControls': source['controls'],
                 'owner': owner, 'panel': panel, 'scope': scope, 'key': key, 'portDefault': expected}
        if field.startswith('colorvalue'):
            entry['sourceAlpha'] = source['default'] >> 24
            if entry['sourceAlpha'] != 0:
                raise ValueError('P9-14-F001 no longer holds: ' + field)
        entry['note'] = SETTINGS_OPTION_NOTES.get(field)
        options.append(entry)
    # The font range in the port is the FontDialog's.
    names = (ROOT / UI / 'lib/name-labels.ts').read_text(encoding='utf-8')
    if f"labelSizeRange = {{ min: {FONT_DIALOG['MinSize']}, max: {FONT_DIALOG['MaxSize']} }}" not in names or '`${labels.size}pt ' not in names:
        raise ValueError('Name sizes are not FontDialog points')
    # Every key the client writes is inventoried, and the option keys report a refused write in their panel.
    sources = {p.relative_to(ROOT / UI).as_posix(): p.read_text(encoding='utf-8') for p in (ROOT / UI).rglob('*')
               if p.suffix in ('.ts', '.svelte') and 'generated' not in p.parts}
    keys = set()
    for text in sources.values():
        keys |= set(re.findall(r"'(freetrain[a-zA-Z.-]*\.[a-zA-Z0-9.-]+)'", text))
    if keys != set(SETTINGS_STORAGE):
        raise ValueError(f'Client storage keys differ from the inventory: {sorted(keys ^ set(SETTINGS_STORAGE))}')
    for key, (panel, ident, where, _) in SETTINGS_STORAGE.items():
        if key not in ''.join(sources.values()):
            raise ValueError('Storage key not found: ' + key)
        if panel in ('settings', 'view', 'sound') and not re.search(rf"recordPreferenceWrite\(\s*'{re.escape(ident)}'\s*,\s*'{panel}'", sources[where]):
            raise ValueError(f'{key} does not report a refused write in {panel}')
    for panel, where in (('settings', 'App.svelte'), ('view', 'MapView.svelte'), ('sound', 'App.svelte')):
        if f"preferenceWriteFailed('{panel}')" not in sources[where]:
            raise ValueError(f'The {panel} panel does not show a refused write')
    registry = sources['lib/game-ui.ts']
    for entry in ("'poles-visible': { kind: 'switch', labelKey: 'showPoles', icon: 'switch', destination: 'view', availability: 'local' }",
                  "'speed-limits-visible': { kind: 'switch', labelKey: 'showSpeedLimits', icon: 'switch', destination: 'view', availability: 'local' }",
                  "panel(['menuItem_option', 'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs'], 'gameOptions', 'settings')"):
        if entry not in registry:
            raise ValueError('Registry entry changed: ' + entry)
    return {
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-08',
        'scope': 'bundled browser/portable',
        'runtimeStatus': 'Every ConfigDialog control and GlobalOptions field is bound to the Settings or View panel, a shared Owner rule, a '
                         'retirement or a native-only disposition; local preferences keep the source defaults per browser and report a '
                         'refused write. No simulation, protocol, save or content change.',
        'counts': {**counts, 'rows': len(SETTINGS_ROWS), 'options': len(options), 'configDialogActions': len(dialog),
                   'storageKeys': len(SETTINGS_STORAGE)},
        'decisions': step['decisions'],
        'fontDialog': FONT_DIALOG,
        'options': options,
        'configDialog': dialog,
        'storage': [{'key': k, 'panel': v[0], 'id': v[1], 'file': UI + v[2], 'purpose': v[3]} for k, v in SETTINGS_STORAGE.items()],
        'portControls': SETTINGS_PORT,
        'adaptations': SETTINGS_ADAPTATIONS,
        'findings': SETTINGS_FINDINGS,
        'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in SETTINGS_ROWS.items()],
        'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in SETTINGS_DESTINATIONS.items()},
        'actions': actions,
    }


def fixture_texts(fixtures):
    """Map every menu source id used by the port to its literal P9-02 fixture text."""
    cases = {c['id']: c for c in fixtures['groups']['menus']['cases']}
    texts = {}

    def walk(items):
        for item in items:
            texts[item['name']] = item['text']
            walk(item.get('items', []))
    for menu in cases['menu-static']['expected']['source']['menus']:
        walk(menu['items'])
    walk(cases['map-window-menu']['expected']['source']['items'])
    for item in cases['contributions']['expected']['source']['items']:
        if item['id'] == SPEED:
            texts[SPEED] = item['text']
            for i, text in enumerate(item['items']):
                texts[f'{SPEED}#{i}'] = text
        elif item['id'] == POLE:
            texts[POLE + ('#hide' if item['menu'] == 'view' else '')] = item['text']
        elif item['kind'] == 'road':
            texts[ROAD] = item['text']
        else:
            texts[item['id']] = item['text']
    return texts, cases


def check_orders(texts, cases):
    def seq(group):
        # The three speed-limit items are one 速度制限 submenu in the source order.
        out = []
        for s in MENU_ORDER[group]:
            if s in FOLDED:
                continue
            text = texts[SPEED] if s.startswith(SPEED + '#') else None if s.startswith('port:') else texts[s]
            if text is not None and not (out and out[-1] == text == texts[SPEED]):
                out.append(text)
        return out
    # Folded, relocated and unshown source items leave the source order they had.
    gone = {texts[s] for s in FOLDED} | {texts[s] for s in RELOCATED} | {texts[s] for s in NOT_SHOWN if s in texts}
    rail = [t for t in cases['rail-orders']['expected']['source']['admissible']]
    chosen = [t for t in rail[2] if t != '-' and t not in gone]
    if seq('rail') != chosen:
        raise ValueError('Rail order is not the recorded admissible order')
    view = [t for g in cases['view-order']['expected']['source']['groups'] for t in g['items'] if t != '-' and t not in gone]
    if seq('view') != view:
        raise ValueError('View order differs from the fixture groups')
    groups = cases['construction-order']['expected']['source']['groups']
    fixed = [t for t in groups[0]['items'] if t not in gone]
    construction = fixed + [t for g in groups[1:] for t in g['items'] if t not in gone]
    produced = seq('construction')
    if produced[:len(fixed)] != fixed or sorted(produced[len(fixed):]) != sorted(construction[len(fixed):]):
        raise ValueError('Construction order differs from the fixture groups')
    if seq('road') != [t for g in cases['road-order']['expected']['source']['groups'] for t in g['items'] if t not in gone]:
        raise ValueError('Road order differs from the fixture')
    static = {m['name']: [i['name'] for i in m['items'] if i['text'] != '-'] for m in cases['menu-static']['expected']['source']['menus']}
    file_items = [s for s in MENU_ORDER['file'] if not s.startswith('port:')]
    if file_items != [s for s in static['menuItem_file'] if s not in NOT_SHOWN and s not in RELOCATED]:
        raise ValueError('File order differs from the fixture')
    return {'rail': 2}


def build():
    review, fixtures = read(REVIEW), read(FIXTURES)
    texts, cases = fixture_texts(fixtures)
    for group, sources in MENU_ORDER.items():
        for source in sources:
            if not source.startswith('port:') and source not in texts:
                raise ValueError('Menu source not in the P9-02 fixtures: ' + source)
    shown = {s for sources in MENU_ORDER.values() for s in sources}
    static_names = set()
    for menu in cases['menu-static']['expected']['source']['menus']:
        for item in menu['items']:
            if item['text'] != '-':
                static_names.add(item['name'])
    missing = sorted(n for n in static_names | MAP_WINDOW if n not in shown and n not in NOT_SHOWN)
    if missing:
        raise ValueError('Source menu items neither shown nor dispositioned: ' + ', '.join(missing))
    contributed = {i['id'] for i in cases['contributions']['expected']['source']['items']} - {'core/framework/MainWindow.cs'}
    for item in contributed:
        if not any(s == item or s.startswith(item + '#') for s in shown):
            raise ValueError('Contributed menu item not shown: ' + item)
    for source, lead in FOLDED.items():
        holder = [g for g, sources in MENU_ORDER.items() if source in sources]
        if len(holder) != 1 or lead not in MENU_ORDER[holder[0]] or lead in FOLDED:
            raise ValueError('Folded item not beside its lead: ' + source)
    for source, (_, port, _) in RELOCATED.items():
        if [g for g, sources in MENU_ORDER.items() if source in sources] != [port]:
            raise ValueError('Relocated item not exactly once in its port menu: ' + source)
    choice = check_orders(texts, cases)
    pairs = {p['toolbar']: p for p in cases['equivalence']['expected']['source']['pairs']}
    if set(pairs) != set(TOOLBAR):
        raise ValueError('Toolbar equivalence does not cover the fixture buttons')
    toolbar = []
    for name, (port, menu) in TOOLBAR.items():
        fixture_menu = pairs[name]['menu']
        if fixture_menu is not None and (menu is None or texts.get(menu) != fixture_menu[-1]):
            raise ValueError('Toolbar menu equivalent differs from the fixture: ' + name)
        toolbar.append({'toolbar': name, 'port': port, 'menu': menu,
                        'fixtureMenu': fixture_menu, 'adaptation': 'P9-03-A03' if name == 'tbBulldoze' else None})
    shortcuts = cases['shortcuts']['expected']['source']['shortcuts']
    if [(s['keys'], s['item']) for s in shortcuts] != [('CtrlQ', 'menuQuit'), ('CtrlM', 'MenuItem_OpenMap')]:
        raise ValueError('Fixture shortcuts changed')

    compiled = [(re.compile(p), d) for p, d in RULES]
    used = set()
    actions = []
    for action in review['actions']:
        if action['disposition'] not in ('p9-residue', 'adaptation'):
            continue
        if 'P9-03' not in json.dumps(action):
            continue
        local = action['id'][len(M):]
        match = next(((i, d) for i, (p, d) in enumerate(compiled) if p.search(local)), None)
        if match is None:
            raise ValueError('Unbound P9-03 action: ' + action['id'])
        used.add(match[0])
        destination, witnesses = DESTINATIONS[match[1]]
        actions.append({'id': action['id'], 'disposition': action['disposition'], 'binding': match[1],
                        'destination': destination})
    unused = [RULES[i][0] for i in range(len(RULES)) if i not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + unused[0])
    step = review['steps']['P9-03']
    counts = {'residue': sum(a['disposition'] == 'p9-residue' for a in actions),
              'adaptation': sum(a['disposition'] == 'adaptation' for a in actions)}
    if counts != {'residue': step['residueActions'], 'adaptation': step['adaptationActions']}:
        raise ValueError(f'P9-03 denominators changed: {counts}')
    if sorted(ROWS) != sorted(step['rows']):
        raise ValueError('P9-03 rows differ from the review')
    texts_step = [t for t in review['texts'] if t.get('consumer') == 'P9-03']
    if sum(t['count'] for t in texts_step) != step['consumerTexts']:
        raise ValueError('P9-03 consumer texts changed')
    for binding, (_, witnesses) in DESTINATIONS.items():
        for path in witnesses:
            if not (ROOT / path).exists():
                raise ValueError(f'Missing witness for {binding}: {path}')

    return {
        'schemaVersion': 1,
        'slices': {'P9-03': {
            'title': step['title'],
            'status': 'delivered',
            'deliveredOn': '2026-12-07',
            'scope': 'bundled browser/portable',
            'runtimeStatus': 'Four menu launchers, tool strip and Ctrl+Q/Ctrl+M bound; no simulation, protocol, save or content change.',
            'counts': {**counts, 'menuSources': sum(len(v) for v in MENU_ORDER.values()), 'toolbarButtons': len(TOOLBAR),
                       'rows': len(ROWS), 'consumerTexts': step['consumerTexts']},
            'decisions': step['decisions'],
            'adaptations': ADAPTATIONS,
            'menu': [{'group': group, 'sources': [{'source': s, 'fixtureText': texts.get(s)} for s in sources]}
                     for group, sources in MENU_ORDER.items()],
            'menuOrderChoice': {'railAdmissibleIndex': choice['rail'], 'finding': 'P9-F011', 'adaptation': 'P9-03-A06'},
            'notShown': [{'source': k, 'owner': v} for k, v in NOT_SHOWN.items()],
            'relocated': [{'source': k, 'sourceMenu': v[0], 'portMenu': v[1], 'adaptation': v[2]} for k, v in RELOCATED.items()],
            'folded': [{'source': k, 'into': v, 'adaptation': 'P9-03-A14'} for k, v in FOLDED.items()],
            'toolbar': toolbar,
            'shortcuts': [{'keys': 'Control+Q', 'source': 'menuQuit', 'destination': 'Leave game', 'adaptation': 'P9-03-A01'},
                          {'keys': 'Control+M', 'source': 'MenuItem_OpenMap', 'destination': 'focus the map view (no menu item, P9-03-A14)', 'decision': 'P9-D007'}],
            'icons': [{'file': 'web/public/assets/menu-bank.png', 'source': 'content/bundled-v2/source/trunk/' + 'plugins/jp.co.tripod.chiname.financial.bank/bank_icon.bmp',
                       'menu': 'plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs', 'kept': True, 'ownerReview': 'approved 2026-12-16 (OWNER-MENU-ICONS-2026-12-16)'},
                      {'file': 'web/public/assets/menu-securities.png', 'source': 'content/bundled-v2/source/trunk/' + 'plugins/jp.co.tripod.chiname.financial.stockmarket/SEC_icon.bmp',
                       'menu': 'plugins/jp.co.tripod.chiname.financial.stockmarket/StockMarketPlugIn.cs', 'kept': True, 'ownerReview': 'approved 2026-12-16 (OWNER-MENU-ICONS-2026-12-16)'}],
            'rows': [{'id': k, 'status': v[0], 'remaining': v[1], 'evidence': v[2]} for k, v in ROWS.items()],
            'texts': [{'path': t['path'], 'count': t['count'], 'disposition': TEXTS, 'step': t['step']} for t in texts_step],
            'witnesses': {k: {'destination': v[0], 'files': v[1]} for k, v in DESTINATIONS.items()},
            'actions': actions,
        }, 'P9-04': build_clock(review, fixtures), 'P9-05': build_appearance(review, fixtures),
            'P9-06': build_map_view(review, fixtures), 'P9-07': build_tracking(review), 'P9-08': build_messages(review, fixtures),
            'P9-09': build_sound(review, fixtures), 'P9-10': build_catalog(review),
            'P9-11': build_categories(review), 'P9-12': build_inspectors(review),
            'P9-13': build_diagnostics(review), 'P9-14': build_settings(review, fixtures)},
        'inputs': [{'path': p, 'sha256': sha(p)} for p in (REVIEW, FIXTURES, CLOCK_RESULTS)],
    }


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument('--write', action='store_true')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args(argv)
    record = build()
    icons = subprocess.run([sys.executable, '-I', str(ROOT / 'scripts/menu-icons.py'), '--check'], capture_output=True, text=True)
    if icons.returncode:
        raise SystemExit(icons.stderr.strip() or icons.stdout.strip())
    about_icons = subprocess.run([sys.executable, '-I', str(ROOT / 'scripts/about-icons.py'), '--check'], capture_output=True, text=True)
    if about_icons.returncode:
        raise SystemExit(about_icons.stderr.strip() or about_icons.stdout.strip())
    sounds = subprocess.run([sys.executable, '-I', str(ROOT / 'scripts/effect-sounds.py'), '--check'], capture_output=True, text=True)
    if sounds.returncode:
        raise SystemExit(sounds.stderr.strip() or sounds.stdout.strip())
    data = json.dumps(record, ensure_ascii=False, indent=2) + '\n'
    if args.write:
        OUTPUT.write_text(data, encoding='utf-8')
    elif args.check and (not OUTPUT.exists() or OUTPUT.read_text(encoding='utf-8') != data):
        raise SystemExit('workflow-delivery.json is stale; run --write')
    s = record['slices']['P9-03']
    print(f"P9-03: {s['counts']['residue']} residue + {s['counts']['adaptation']} adaptation actions, "
          f"{s['counts']['menuSources']} menu sources, {s['counts']['toolbarButtons']} toolbar buttons, {len(s['rows'])} rows")
    c = record['slices']['P9-04']
    print(f"P9-04: {c['counts']['residue']} residue actions, {c['counts']['clockItems']} clock items, {len(c['rows'])} rows, "
          f"Fastest gate over {len(c['fastestGate']['worlds'])} worlds")
    a = record['slices']['P9-05']
    print(f"P9-05: {a['counts']['residue']} residue + {a['counts']['closure']} closure actions, {a['counts']['fixtureCases']} fixture cases, "
          f"{len(a['rows'])} rows")
    v = record['slices']['P9-06']
    print(f"P9-06: {v['counts']['residue']} residue + {v['counts']['closure']} closure actions, {v['counts']['fixtureCases']} fixture cases, "
          f"{len(v['rows'])} rows")
    t = record['slices']['P9-07']
    print(f"P9-07: {t['counts']['residue']} residue + {t['counts']['closure']} closure actions, {len(t['rows'])} rows, "
          f"{len(t['adaptations'])} adaptations")
    m = record['slices']['P9-08']
    print(f"P9-08: {m['counts']['residue']} residue + {m['counts']['closure']} closure actions, {m['counts']['fixtureCases']} fixture cases, "
          f"{len(m['rows'])} rows, {len(m['adaptations'])} adaptations")
    e = record['slices']['P9-09']
    print(f"P9-09: {e['counts']['residue']} residue actions, {e['counts']['fixtureCases']} fixture cases, "
          f"{len(e['rows'])} rows, {len(e['adaptations'])} adaptations")
    g = record['slices']['P9-10']
    print(f"P9-10: {g['counts']['closure']} closure actions, {g['counts']['selectorFamilies']} selector families, "
          f"{len(g['rows'])} rows, {len(g['adaptations'])} adaptations")
    k = record['slices']['P9-11']
    print(f"P9-11: {k['counts']['closure']} closure actions, {k['counts']['taxonomyCategories']} source categories, "
          f"{len(k['rows'])} rows, {len(k['adaptations'])} adaptations")
    d = record['slices']['P9-13']
    print(f"P9-13: {d['counts']['residue']} residue + {d['counts']['closure']} closure actions, {d['counts']['bundledPlugins']} bundled plugins, "
          f"{len(d['rows'])} rows, {len(d['adaptations'])} adaptations, {len(d['findings'])} findings")
    o = record['slices']['P9-14']
    print(f"P9-14: {o['counts']['closure']} closure actions, {o['counts']['options']} options, {o['counts']['configDialogActions']} ConfigDialog actions, "
          f"{o['counts']['storageKeys']} storage keys, {len(o['rows'])} rows, {len(o['adaptations'])} adaptations")
    n = record['slices']['P9-12']
    print(f"P9-12: {n['counts']['closure']} closure actions, {len(n['rows'])} rows, {len(n['adaptations'])} adaptations, "
          f"{len(n['findings'])} findings")


if __name__ == '__main__':
    main()
