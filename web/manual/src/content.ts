export type Locale = 'en' | 'ja';
// A body entry is a paragraph, or an array of strings shown as a bulleted list.
// external is one outside link shown after the body (opens in a new tab).
export type Section = { id: string; title: string; body: (string | string[])[]; links?: string[]; external?: { href: string; label: string }; screenshot?: { file: string; width: number; height: number; caption: string; alt: string } };

export const issueTracker = 'https://github.com/FreeTrain-Online/freetrain/issues';
export type Chapter = { id: string; title: string; intro: string; sections: Section[] };

export const chapters: Record<Locale, Chapter[]> = {
  en: [
    { id: 'interface', title: 'Interface and controls', intro: 'Start with the map, then choose a task. The menus and tool strip lead to the same game actions.', sections: [
      { id: 'map', title: 'Move around the map', body: ['Drag the map to pan. Use the map controls to zoom, turn the view, or change the height cut. The minimap helps you return to a place quickly.', 'Select an object to inspect it. Ctrl+M moves keyboard focus to the map. To follow a train, open View → Train information, choose the train and press Follow train.'], links: ['worlds', 'railway'] },
      { id: 'controls', title: 'Mouse and keyboard', body: [[
        'Pan: drag with any mouse button or one finger, or scroll with two fingers on a trackpad. Hold Ctrl or Shift as you press to pan twice as far, or both for four times as far.',
        'Zoom: mouse wheel, trackpad pinch, + / − or the zoom buttons, between 50% and 400%. The wheel and pinch zoom around the pointer. Select the zoom percentage to return to the default zoom.',
        'Height cut: the numbered button beside the zoom controls shows the current level; select it to open a slider. Shift+wheel, or Alt/Option with − / +, moves it one level. On the slider, None shows every level and Surface cuts at the water level.',
        'Time: with the map focused, Space runs or pauses game time and N advances one step (one minute of game time) while paused, when your role permits it.',
        'Tasks: with the map focused, a letter opens a task: I Inspect, T Track, S Slope, B Bridge, V Girder viaduct, U Tunnel, J Stations, F Signals, L Speed limits, E Electric poles, A Railway accessories, H Train garage, D Road construction, P Cars, G Modify terrain, O Land and ground cover, C City buildings, K Soccer stadium, R Remove.',
        'Ctrl+M moves keyboard focus to the map; Ctrl+Q leaves the game. In a toolbar, the arrow keys, Home and End move between buttons.',
      ]], links: ['railway', 'worlds'] },
      { id: 'tasks', title: 'Choose and review a task', body: ['Choose a construction or management task from the menu or tool strip. A task card describes what to select on the map and shows a preview before a shared change is committed.', 'The catalog lets you choose a design or vehicle. Available choices depend on the world and installed content. Cancel a preview if the placement is not what you intended.', 'With a mouse there is no separate confirmation. Buildings, the stadium, station buildings, platforms, stairs, slopes, railway accessories, signals, electric poles and cars show an outline that follows the pointer, and a left click builds there at once. Track, roads, bridges, viaducts, tunnels, speed limits, passages, land, ground cover, fences and terrain rectangles take two points: click the first, and the preview then follows the pointer until the second click builds. Removal works the same way: the pointed object, or the line from the first point, is highlighted, and the click removes it at once. Moving off the map clears the outline. On a touch screen, tap the location or both points, review the preview, then confirm. The Remove buttons in information panels also show the preview and wait for confirmation.'], links: ['railway', 'trains'] },
      { id: 'time', title: 'Time, appearance and preferences', body: ['The time controls pause, resume and change the shared simulation speed when your role permits it. View settings such as day and night, minimap and labels affect your own display.', 'The clock’s menu sets the map to follow the game time between day and night, or to show always day or always night. In View, clear Show electric poles to hide the poles; this helps when you build under stacked viaducts.', 'Game settings include language and message presentation. Settings → Music & sound chooses the music: None, Ambient, which repeats a random piece for 2–4 minutes and finishes the current pass before resting, or Choose track, which repeats one track. The tunes are the original ones, recorded on an emulated PC-98 FM sound chip. The same panel turns sound effects on or off, sets the music and sound effects volumes, and previews the departure bells. Music starts at your next click or key press and pauses while the tab is hidden. These local preferences do not change another player’s view.'], links: ['saves'] },
    ] },
    { id: 'worlds', title: 'Worlds and terrain', intro: 'Create a world, shape its ground and prepare space for transport and development.', sections: [
      { id: 'create', title: 'Create a world', body: ['Game → New world offers an empty world, a generated landscape or a heightmap upload. Review dimensions, water and the preview before the Owner confirms the new world.', 'A new world replaces the current shared world. Save a copy first when you want to keep the current one.'], links: ['saves'] },
      { id: 'terrain', title: 'Shape terrain', body: ['Modify terrain raises, digs and repairs ground; the rectangle and terrace controls help work across larger areas.', 'To shape ground by hand, click the corner where four voxels meet, then hold the left mouse button on the map to keep raising or lowering it; drag to move to other corners. Each step moves the corner a quarter level, and Shift reverses the direction. Painting applies at once and can remove forests or land ownership; release the button or press Escape to stop. A brief click changes the corner once and keeps it selected for the Raise corner and Lower corner buttons. On a touch screen, a brief tap previews the change instead, which you then confirm.', 'The Terraces and cuts tool makes level ground on a hillside. A terrace raises one voxel of bare ground or slope by a level into flat ground, for example to carry track or a road along a hillside. A cut digs a sloping voxel down to flat ground at its own level, for a level route through a low ridge; it is refused next to ground a full level higher. Both can be undone, and both remove forests and land ownership.', 'A height cut changes what is visible, not the terrain itself. Ground cover, forests, fields, creeks and fences are separate land tools.'], links: ['city', 'railway'], screenshot: { file: 'raise-terrain.png', width: 230, height: 155, caption: 'Raising terrain corners on the map.', alt: 'Two raised terrain corners and a selected corner on the game map.' } },
      { id: 'land', title: 'Land and removal', body: ['Inspect land value before buying or selling land. Construction, ownership and development can affect its value. Automatic development never builds on land you own.', 'Use the relevant remove tool for track, structures or ground cover. Check the preview: nearby rails, stations and slopes may restrict a change.'], links: ['city'] },
    ] },
    { id: 'railway', title: 'Railway construction', intro: 'Plan connected track first, then add the infrastructure that gives it a purpose.', sections: [
      { id: 'track', title: 'Lay and remove track', body: ['Choose Track, select a design and mark the route on the map. The preview shows whether the route is legal. With a mouse, the route follows the pointer from the start, and the click on its end lays or removes it at once; on a touch screen, tap both ends and confirm the preview. Slopes, bridges, tunnels and crossings have their own construction choices.', 'To lay a route with bends, click to set the start, on existing track or at ground level. Then hold Shift and click on the map to add each node the track should pass through; the preview follows the pointer. Finally, click without Shift to set the end and lay the whole route. Shift-click a node to remove it, or click the start again to close a loop. A route can have up to 10 nodes.', 'In removal, the affected route is highlighted before the click. A supported structure or occupied track may need another change first.'], links: ['worlds', 'stations'], screenshot: { file: 'track-route-preview.png', width: 862, height: 490, caption: 'Start at A, mark bends at B and C, then finish at D.', alt: 'Existing track ends at A. A teal planned route passes through B and C to D on the game map.' } },
      { id: 'limits', title: 'Track rules and structures', body: ['The preview rejects a route that breaks these rules. Lengths and distances are counted in voxels.', [
        'Track turns at most 45° in one voxel, so a right-angle turn needs at least two voxels.',
        'Track cannot pass through buildings or other occupied voxels.',
        'Slope track climbs one level over four voxels.',
        'Elevated track: continue from the top of a slope, or enter a higher level. Piers are added below it automatically.',
        'Underground track: enter a level below the ground, and use the height cut to see it.',
        'A bridge runs straight along the X or Y axis.',
        'A girder viaduct runs straight in one of eight directions, and every voxel must be above the ground below it.',
        'A tunnel runs along the X or Y axis, at or above the water level, through at least one voxel of sloped mountain ground.',
        'A platform needs straight ordinary track; see Stations and passengers.',
      ]], links: ['stations', 'worlds'] },
      { id: 'equipment', title: 'Add railway equipment', body: ['Signals, speed limits, poles and other railway structures use their own tasks and catalogs. Their availability depends on the selected world and content.', 'Speed limits slow trains along a section. Signals do not block: there is no automatic block signalling, and a train stops at a signal only when its TAT timetable says so. Trains under the Simple controller pass signals. A faster train that catches up with a slower one makes an emergency stop right behind it, then follows it. Three-aspect and shunting signals work the same way, so choose by appearance.', 'Electric poles and other decorative structures do not affect trains, and do not by themselves create a train service.'], links: ['trains'] },
      { id: 'roads', title: 'Roads and crossings', body: ['Choose a bundled road style and mark a straight road along the X or Y axis. Both ends are on one level: the start takes its level from the road, rail or ground visible there, or enter a level to build above or below ground.', 'To build a road with corners, click to set the start, then hold Shift and click to add each node the road should pass through. Each leg runs straight along the X or Y axis from the previous node, so the road goes straight on or turns 90 degrees at every node. Click without Shift to build the whole road at once, or click the start again to close and build a loop. Shift-click a node to remove it. A road can have up to 10 nodes.', 'Roads can cross railway track and influence city development. Roads appear only where you build them; development does not extend them.', 'Road → Cars places parked cars, trucks and buses on a road voxel, for decoration. Choose a car type in the catalog: each vehicle comes facing right or left, in either lane. Then choose one of its colours and point at a road; the road sets which way the car faces. Cars are free and never move. Track or road that would make a level crossing under a car is refused until you remove the car. A car can replace another car but not a level crossing, electric pole or road accessory. Remove takes away only the car at the point, and removing a road also removes its cars.'], links: ['city'] },
    ] },
    { id: 'stations', title: 'Stations and passengers', intro: 'A station needs a usable platform, a connected building and a train service.', sections: [
      { id: 'build', title: 'Build a station', body: ['A station is a station building and the platforms connected to it. Build each one in the Stations task. A new platform connects automatically to a station building within 8 voxels of the platform, up to one level higher or lower, or directly above or below it.', [
        'A platform is 1 to 100 voxels long. A train longer than the platform does not stop there.',
        'A platform needs empty voxels or straight ordinary track with no train on it. It cannot be built on curves, junctions or special track.',
        'A slim platform, roofed or unroofed, runs beside one track. A wide platform has a track to the right of its chosen direction and, if you choose, a second track to the left.',
        'Enter a level to build an elevated or underground platform.',
        'For an island platform between two tracks, build a slim platform on each track, back to back.',
      ], 'Inspect a platform to change its name, its connection and its departure bell. A platform can connect to a station building, or to another platform that is already connected. A platform with no connection shows a warning, and trains pass through it without stopping.', 'Footbridges are decoration only: they do not connect platforms or stations. Build the passage first, across slim platforms at right angles, then add stairs on a slim platform next to it.'], links: ['railway', 'trains'], screenshot: { file: 'platform-preview.png', width: 340, height: 175, caption: 'An existing platform and an outlined placement preview.', alt: 'A built platform beside a teal platform preview on the game map.' } },
      { id: 'service', title: 'Start passenger service', body: ['Place the train on track connected to a station and let it run. Under the Simple controller, a train stops automatically at every connected platform long enough for it, and waits there for 30 minutes; assign a TAT timetable only if you want to change where or how long it stops. The station information and station list show demand, service and current state.', 'Completed city buildings within 10 voxels of a station building supply its passengers; a stadium reaches 20 voxels. Distance is measured to the station building, not to its platforms. A large building is measured from one reference voxel, so having part of it in range is not always enough. A building shares its passengers among at most four nearby stations.', 'A building supplies its outgoing population, the people leaving it this hour, divided among its stations. Each station’s share is capped by the land value under the building and by the building’s size, so a large population on cheap land supplies few passengers until land value rises. A stadium’s share is not capped.', 'Station information shows Current demand and Actually waiting. Waiting is current demand minus the passengers already taken. Each departing train takes about 30% of those waiting, adjusted for the train’s amenity and limited by its capacity. Fares grow with the distance between the stations where passengers board and leave.'], links: ['trains', 'city'] },
      { id: 'diagnose', title: 'When a train does not stop', body: ['Work through these checks in order:', [
        'Is the platform connected? A disconnected platform shows a warning; inspect it and choose a connection.',
        'Is the platform at least as long as the train?',
        'Does the train run along the platform’s track, rather than a parallel or crossing track?',
        'Does the train’s controller stop here? Simple stops at every connected platform long enough for the train. A TAT timetable stops only where its rules say, and can be set to pass.',
        'Is the train held elsewhere? Signals and junction routes can keep it away from the platform.',
      ], 'Station information has a Stop and passenger check: choose a platform and a train to see why that train stops or passes now. If a train stops but no one boards, demand is zero. Check that there are completed city buildings within the station’s catchment.'], links: ['trains', 'troubleshooting'] },
    ] },
    { id: 'trains', title: 'Trains and timetables', intro: 'Buy a formation, place it on a route and give it a controller that matches the service you want.', sections: [
      { id: 'buy', title: 'Buy and place trains', body: ['Open Trains to browse the vehicle catalog, review a formation and buy it. Owned trains can be placed on suitable track, withdrawn and placed again. Allowed lengths depend on the vehicle: some can be bought at any length up to 100 cars, others only at the lengths their designer chose. A formation stays as bought; trains cannot be coupled or split.', 'To place a train, pick its tail position on the track; the formation follows the track from there at one level. Tick Reverse placement direction to make it face the other way. Pause time before you confirm, so the preview stays current.', 'Withdraw a train before selling it. Withdrawing keeps the train and earns nothing; selling shows a quote first. A train sells for half its price within a year of purchase, a third in the second year, a quarter in the third, and so on. After a train starts moving, View → Train information shows its details and can move the map to it or follow it.'], links: ['railway'] },
      { id: 'rules', title: 'Set a service pattern', body: ['Every train runs under a controller. Simple stops at every connected platform long enough for the train and waits 30 minutes. A TAT timetable sets stops, waits, passes and junction routes for each station or signal by time; if no junction rule matches, the train takes the default route.', 'Configure a controller and assign it to a train, then review the route and station results while the train runs. Controllers can be renamed, copied and managed separately from trains. Rule files can be imported, appended or exported.', 'A station’s rules apply to all its platforms and to both directions. To treat one platform or direction differently, place a signal one voxel beyond the platform end, facing that direction, and give the signal its own rules; a signal applies only to trains travelling its way. For example, set the station to Depart 12:00 and a signal facing the other direction to Depart 13:00. Passengers always leave a train that stops at a station. To hold a train without passengers getting off, let it pass the station and stop at a signal, where no passengers board or leave.'], links: ['stations'] },
      { id: 'turning', title: 'Turn trains back', body: ['At the end of a track, a train reverses at once and runs back, so a train hauled by a locomotive then pushes its cars. To keep the locomotive in front, run the train round a loop or a triangular junction, or use the TAT action Turning reverse or Turning forwarding at a station or signal on straight track; these reorder the cars before departure.', 'Track can run to the edge of the map. A train that leaves the map returns after a while, reversed: on a track running beside it to the edge, if there is one, otherwise on the same track. A double track to the map edge therefore works like a loop.'], links: ['railway', 'stations'] },
      { id: 'groups', title: 'Organize trains', body: ['Groups organize trains and can be nested. To share a controller, assign it to a group, then set each train to Use group controller, or a sub-group to Use parent group controller. A train with its own controller keeps it, even when moved to another group. Groups cannot be deleted.', 'Train information shows a train’s current movement and service state. Withdraw or reverse a train through the train actions when a route needs correction.'], links: ['stations', 'troubleshooting'] },
    ] },
    { id: 'city', title: 'City and economy', intro: 'Develop land around transport, then read the financial results of your decisions.', sections: [
      { id: 'buildings', title: 'Build and develop', body: ['City building tasks offer residences, workplaces, farms, forests and special structures. Choose a design, then move the pointer over the map: an outline of the footprint follows it and shows whether it can be built there. Click to build. On a touch screen, tap a location, review the footprint, then confirm. Roads and stations influence growth.', 'Cities also grow by themselves around stations; see Tune city development. Automatic development never builds on land you own. Inspect buildings and land values to understand a location.', 'Inspecting a completed building shows its residents, its land value, and a meter of the people on the move this hour. The red bar to the left of the midpoint is outgoing: the people leaving, who become passengers at nearby stations. The green bar to the right is incoming: the people arriving, shown for reference. The longer bar marks the busier direction.', 'Construction sites progress only on weekdays, from 9:00 to 18:00 game time.'], links: ['worlds', 'stations'] },
      { id: 'development', title: 'Tune city development', body: ['Cities grow by themselves. Passengers getting off at a station raise the land value there, and land value spreads to neighbouring voxels. Each station draws new buildings within a range that widens as its land value rises. A new building’s price lies between a minimum set by the land value and a maximum set by how many passengers have got off nearby. Cheap buildings on valuable land can be rebuilt as more expensive ones.', 'Game → Settings → City growth parameters holds the eleven values behind this growth, in three groups: Land value, Development strength and Building price. The hint under each value says what a larger value does. The values are rules of the world and are saved with it.', 'To pause automatic growth in a world, clear Enable city growth at the top of the panel and Apply. No new buildings then appear and none are rebuilt. Land value keeps spreading, construction sites already started are finished, and you can still build city buildings yourself. Select it again to resume growth.', 'Everyone can see the current values; only the Owner can apply changes. Apply replaces all eleven values and the growth switch at once, and each value takes effect the next time the simulation uses it. If the values change while you are editing, Cancel to see the current ones, then edit again.', 'Land value spreads at a fixed interval, shown in the panel. The interval is taken from the land-value increase correction when land value first becomes active in the world, and stays the same afterwards. Changing the correction later only changes how much land value arriving passengers add.'], links: ['stations'] },
      { id: 'reports', title: 'Read the accounts', body: ['The account summary, histories and balance sheet show different views of income, costs and assets. Use them to follow passenger service, construction and trading over time. Road construction is booked under Bus, the category’s name in the original game; there is no bus service, and the parked cars and buses that Road → Cars places never move.', 'The stock market, subsidiary market, bank and bankbook are separate financial workflows. Review a quote before committing a transaction. The bank and the stock market are open on weekdays from 9:00 to 17:00.', 'There is no game over. If funds run out, the game reports bankruptcy and adds funds so play continues. The Owner chooses the amount under Bankruptcy in the game settings. These additions are not counted as sales.'], links: ['saves'] },
      { id: 'stadium', title: 'Stadium and events', body: ['A stadium can be built and managed as a city property. Events create passenger demand that a suitable station and train service can carry.', 'Inspect the stadium and station together when planning event traffic.'], links: ['stations'] },
    ] },
    { id: 'saves', title: 'Saves and multiplayer', intro: 'The world is shared during a session. Save and restore operations are controlled actions.', sections: [
      { id: 'save', title: 'Save and restore', body: [
        'As Owner, open Game → Save and restore. Choose a server slot and select Save slot, or select Download save to keep an independent copy. The slot details can show the date, minimap, dimensions, game time, cash and counts of trains and stations.',
        'To reopen a server save, select its slot and choose Load slot. To reopen a local FreeTrain Online save, choose Upload save or drop the file onto the game window. Review the confirmation before replacing the shared world. It opens paused for everyone.',
        'This release loads current-format Save 15 JSON files, up to 256 MiB. Keep a copy that matches your server version. Choose the file again when you return to a local save. Server slots are the in-game list of saved worlds.',
      ], links: ['troubleshooting'] },
      { id: 'import', title: 'Import a FreeTrain EX Av save', body: [
        'The Owner can upload or drop a .ftgd or .ftgt file up to 64 MiB from ExAV 0.4, 0.6.x or stable 2.1.1.12 in the UC format. The importer uses the bundled gameplay definitions. BZ-compressed saves, .ftgd3, FreeTrain Ex and original FreeTrain saves are outside its coverage. Keep the original file.',
        'The game checks the file and shows counts of what it can keep and what it will omit. Save a copy of the current world before replacing it. Select Import to proceed. Cancel or press Escape while processing to keep the current world. The progress dialog disables cancellation once replacement begins.',
        'Terrain and track are retained. Objects that need unavailable definitions can be omitted, along with things that depend on them, such as a train using a missing vehicle type. A removed signal leaves plain track. A missing departure bell can become the bundled default bell. Desktop view settings and the selected desktop music are left out.',
        'After import, copy the text from Import report before closing it. Start with the summary, then check Plugins not imported for names, content sets, IDs and instance counts. Look under Other removals and Adjusted for dependent changes and other adjustments, and read the continuation notes. A report that says every object was imported can still list defaults and differences, such as new random seeds outside the stock market. Download a new FreeTrain Online save to keep the imported world.',
      ], links: ['troubleshooting'] },
      { id: 'recovery', title: 'Recover a world', body: [
        'After a server restart, check the map and game time. The server normally restores its last successful automatic checkpoint and opens paused. A crash can lose changes made since that checkpoint. If the checkpoint was rejected, tell the server operator and restore a named slot or a downloaded backup. The Automatic checkpoint entry in the slot list can be loaded when it is available.',
        'If a current-format file or slot has different content, review Load this save with changed content?. The server matches the saved objects by ID and checks that the world can load. If a required ID is missing or validation fails, use the offered report to identify what the server needs. Restore compatible content or choose another backup. Changes are applied only after a successful check and confirmation.',
        'A corrupt file or an unsupported save format is rejected before replacement. Keep the original backup and use a separate download for important milestones.',
      ], links: ['troubleshooting'] },
      { id: 'roles', title: 'Share a session', body: ['The Owner manages the world and shared time. An Operator can make permitted changes; an Observer can inspect. The session view shows participants and connection state.', 'Map position, display appearance, language, music and sound settings are local. A shared world change is visible to other connected players.'], links: ['interface'] },
      { id: 'reconnect', title: 'Reconnect safely', body: ['A temporary disconnect pauses your ability to issue commands. Wait for reconnection, then check the world and any unfinished preview before continuing. For a persistent problem, use the error details and report information.'], links: ['troubleshooting'] },
    ] },
    { id: 'troubleshooting', title: 'Troubleshooting and glossary', intro: 'Start with the current message, the selected object and the session state.', sections: [
      { id: 'problems', title: 'Common checks', body: ['If construction is unavailable, inspect the preview and its reason, the selected content, land or track connection, and your session role.', 'If a save is rejected, compare its format, rules and required packs with the installed set. If a train does not stop, work through the station and timetable checks.'], links: ['saves', 'stations'] },
      { id: 'media', title: 'Missing pictures or sounds', body: ['A red X on each voxel occupied by an object means this browser could not load its picture. You can still select the object. A sound that fails to load is silent.', 'Under Help in the Game menu, open Installed plugins. Check Missing pictures and sounds for the content set, plugin, contribution, file and reason. Reload the page to retry. The Import report lists objects omitted during ExAV import.'], links: ['saves'] },
      { id: 'report', title: 'Report a problem', body: ['Report problems on the FreeTrain Online issue tracker on GitHub. Search the existing issues first; if the problem is already there, add what you know to that issue.', [
        'Report one problem per issue.',
        'Try to make the problem happen again, then list the steps, what you expected and what happened instead.',
        'If an error message appeared, open its details and copy them into the issue. They include build and session information but no saved world.',
        'For drawing or layout problems, attach a screenshot.',
        'Include the relevant lines of the import report or missing-media list if available. Say which optional plugins are installed, and whether the problem still happens without them.',
      ]], external: { href: issueTracker, label: 'Open the issue tracker' }, links: ['interface'] },
      { id: 'terms', title: 'Terms', body: [[
        'Voxel: one cube of map space. Positions, lengths and distances are counted in voxels.',
        'Level: the height of a voxel. A world’s number of levels is set when it is created.',
        'Height cut: hides everything above a chosen level, so you can see and build underground or behind tall structures.',
        'Elevated: track or a structure that does not rest on the ground.',
        'Junction: a place where track splits into two routes.',
        'Platform: the trackside stopping place connected to a station building.',
        'Station: a station building and its connected platforms.',
        'Catchment: the area from which a station receives demand.',
        'Controller: the running rules assigned to a train or group, either Simple or a TAT timetable.',
        'Signal: a place on the track where TAT timetable rules can apply, as at a station.',
        'Forwarding: running a train without picking up passengers.',
        'Terrace: hillside ground raised by one level into a flat voxel.',
        'Cut: a sloping voxel dug down to flat ground, for a level route through a low ridge.',
        'Plugin: a set of buildings, vehicles or other content. Game → Installed plugins lists the plugins and content sets in use.',
      ]], links: ['trains', 'stations', 'city'] },
    ] },
  ],
  ja: [
    { id: 'interface', title: '画面と操作', intro: '地図を見てから作業を選びます。メニューとツールバーから同じ操作を始められます。', sections: [
      { id: 'map', title: '地図を移動する', body: ['地図をドラッグすると移動できます。地図の操作で拡大・縮小、回転、高さの表示範囲を変更できます。ミニマップは場所を探すときに役立ちます。', '対象を選ぶと情報を確認できます。Ctrl+M で地図にキーボードのフォーカスを移します。列車を追うには「表示 → 列車の情報」で列車を選び、「列車を追跡」を押します。'], links: ['worlds', 'railway'] },
      { id: 'controls', title: 'マウスとキーボード', body: [[
        '移動：どのマウスボタンでも1本指でもドラッグするか、トラックパッドを2本指でスクロールします。押すときにCtrlかShiftを押していると2倍、両方で4倍移動します。',
        'ズーム：マウスホイール、トラックパッドのピンチ、+ / − キー、拡大・縮小ボタンで50%～400%の間で変更します。ホイールとピンチはポインターを中心にズームします。倍率の表示を選ぶと標準の倍率に戻ります。',
        '高さ表示：ズーム操作の横にある番号のボタンに現在の高さが表示され、選ぶとスライダーが開きます。Shift+ホイール、またはAlt/Optionと − / + で1段ずつ変えます。スライダーでは、「なし」はすべての高さを表示し、「地表」は水面の高さで切ります。',
        '時間：権限があれば、地図にフォーカスがあるときにSpaceでゲーム時間の進行・一時停止を切り替え、一時停止中はNで1ステップ（ゲーム内の1分）進めます。',
        '作業：地図にフォーカスがあるとき、文字キーで作業を開きます。I 調査、T 線路、S 勾配線路、B 鉄橋、V ガード高架、U トンネル、J 駅、F 信号、L 速度制限、E 架線柱、A 鉄道アクセサリ、H 機関庫、D 道路工事、P 自動車、G 地形操作、O 土地・地表、C 都市の建物、K サッカースタジアム、R 撤去。',
        'Ctrl+M で地図にキーボードのフォーカスを移し、Ctrl+Q でゲームを退出します。ツールバーでは矢印キー、Home、End でボタン間を移動します。',
      ]], links: ['railway', 'worlds'] },
      { id: 'tasks', title: '作業を選んで確認する', body: ['建設や管理の作業はメニューまたはツールバーから選びます。作業カードに地図で選ぶ対象と、共有する変更を確定する前のプレビューが表示されます。', 'カタログから設計や車両を選びます。選択肢はマップや導入済みコンテンツによって変わります。意図と違う配置は確定前に取り消してください。', 'マウスでは確定の操作はありません。建物、スタジアム、駅舎、ホーム、階段、勾配線路、鉄道アクセサリ、信号、架線柱、自動車の輪郭がポインターに追従し、左クリックするとその場所にすぐ建設します。線路、道路、鉄橋、高架、トンネル、速度制限、通路、土地、地表、柵、地形の範囲は2点で指定します。最初の点をクリックするとプレビューがポインターに追従し、2回目のクリックで建設します。撤去も同じで、ポインターの下の対象や最初の点からの範囲が強調表示され、クリックするとすぐに撤去します。地図の外へポインターを動かすと輪郭は消えます。タッチ画面では場所または両方の点をタップし、プレビューを確認してから確定します。情報パネルの撤去ボタンでも、プレビューを確認してから確定します。'], links: ['railway', 'trains'] },
      { id: 'time', title: '時間・表示・設定', body: ['権限があれば、時間の操作で共有シミュレーションの一時停止、再開、速度変更ができます。昼夜、ミニマップ、名前表示は自分の画面だけに適用されます。', '時計のメニューでは、地図の昼夜をゲーム時刻に合わせるか、常に昼・常に夜にするかを選べます。「表示」で「架線柱を表示」をオフにすると架線柱が隠れ、重なった高架の下で工事するときに便利です。', 'ゲーム設定には言語とメッセージ表示があります。「設定」→「音楽・効果音」では、音楽を「なし」「アンビエント」（数分おきにランダムな曲を1回流します）「曲を選ぶ」（選んだ曲をくり返します）から選べます。曲は、PC-98のFM音源のエミュレーションで録音した元の曲です。同じ画面で、効果音のオン・オフ、音楽と効果音の音量、発車ベルの試聴もできます。音楽は次にクリックするかキーを押すと始まり、タブが非表示の間は一時停止します。これらのローカル設定はほかの参加者の画面を変えません。'], links: ['saves'] },
    ] },
    { id: 'worlds', title: 'マップと地形', intro: 'マップを作成し、地形を整えて交通と開発の場所を用意します。', sections: [
      { id: 'create', title: 'マップを作成する', body: ['「ゲーム → 新しいマップ」では平地、生成地形、標高画像のアップロードを選べます。大きさ、水位、プレビューを確認してからオーナーが確定します。', '新しいマップは現在の共有マップを置き換えます。残したい場合は先に保存してください。'], links: ['saves'] },
      { id: 'terrain', title: '地形を整える', body: ['「地形操作」で土地を上げ、掘り、修復できます。矩形と段丘の操作では広い範囲を扱えます。', '手で地形を整えるには、4つのボクセルが接する角をクリックし、地図上で左ボタンを押し続けて隆起または掘削を続けます。ドラッグするとほかの角へ移動します。1回で角が1/4段変わり、Shiftを押すと方向が逆になります。この操作はすぐに反映され、森林や土地の所有権が失われることがあります。ボタンを離すかEscapeで止めます。角を短くクリックすると1回だけ変更し、その角は隆起・掘削ボタン用に選択されたままになります。タッチ画面では短くタップすると変更をプレビューし、確定して反映します。', '「雛壇と切り通し」で斜面に平地を作れます。雛壇は、何もない地面か斜面のボクセルを1段盛り上げて平らにします。斜面に沿って線路や道路を通すときなどに使います。切り通しは、斜面のボクセルをその高さの平地まで削り、低い尾根を水平に抜ける経路を作ります。隣に1段以上高い地面があると作れません。どちらも元に戻せますが、森林と土地の所有権は失われます。', '高さの表示範囲は見え方だけを変え、地形そのものは変更しません。地表、森林、田畑、小川、柵は別の土地ツールです。'], links: ['city', 'railway'], screenshot: { file: 'raise-terrain.png', width: 230, height: 155, caption: '地図上で地形の角を上げます。', alt: 'ゲームの地図上に、上げた地形の角が二つと選択中の角が表示されています。' } },
      { id: 'land', title: '土地と撤去', body: ['土地を売買する前に地価を調べます。建設、所有、開発によって価値が変わることがあります。所有している土地には自動発展で建物が建ちません。', '線路、建物、地表にはそれぞれの撤去ツールを使います。近くの線路、駅、斜面のために変更できない場合があるので、プレビューを確認してください。'], links: ['city'] },
    ] },
    { id: 'railway', title: '鉄道建設', intro: 'まず線路をつなぎ、次に運行に必要な設備を追加します。', sections: [
      { id: 'track', title: '線路を敷く・撤去する', body: ['線路を選び、設計を選択して地図上で経路を指定します。プレビューに建設可能かどうかが表示されます。マウスでは始点からプレビューがポインターに追従し、終点をクリックするとすぐに敷設または撤去します。タッチ画面では両端をタップし、プレビューを確認してから確定します。勾配、橋、トンネル、踏切には専用の選択肢があります。', '曲がる経路を敷くには、まず既設線路上か地面の高さでクリックして始点を決めます。次にShiftキーを押しながら地図をクリックし、線路が通る中間点を追加します。プレビューはポインターに追従します。最後にShiftなしでクリックすると終点が決まり、経路全体を敷設します。中間点はShift+クリックで削除でき、始点をもう一度クリックするとループを閉じます。点は最大10個です。', '撤去では、クリックする前に影響する経路が強調表示されます。支えられている構造物や列車がある場合は、先に別の変更が必要なことがあります。'], links: ['worlds', 'stations'], screenshot: { file: 'track-route-preview.png', width: 862, height: 490, caption: 'Aから始め、B・Cで曲がり、Dを終点にします。', alt: '既存の線路がAで終わり、青緑色の予定経路がBとCを通ってDまで延びています。' } },
      { id: 'limits', title: '線路の条件と構造物', body: ['次の条件に合わない経路はプレビューで拒否されます。長さと距離はボクセル単位で数えます。', [
        '線路は1ボクセルで最大45°しか曲がれません。直角に曲げるには2ボクセル以上必要です。',
        '建物などで埋まっているボクセルには線路を通せません。',
        '勾配線路は4ボクセルで1段上がります。',
        '高架線路：勾配線路の上端から続けて敷くか、高い高さを入力します。下には自動的に橋脚が付きます。',
        '地下線路：地面より低い高さを入力し、高さ表示で確認します。',
        '鉄橋はX軸かY軸に沿ってまっすぐ架けます。',
        'ガード高架は8方向のいずれかにまっすぐ延び、すべてのボクセルが下の地面より上にある必要があります。',
        'トンネルはX軸かY軸に沿い、水位以上で、山の斜面のボクセルを1つ以上通る必要があります。',
        'ホームには通常の直線線路が必要です。「駅と旅客」を参照してください。',
      ]], links: ['stations', 'worlds'] },
      { id: 'equipment', title: '鉄道設備を追加する', body: ['信号、速度制限、架線柱などはそれぞれの作業とカタログから選びます。使用できるものはマップとコンテンツによって変わります。', '速度制限は区間内の列車を減速させます。信号は閉塞を行いません。自動閉塞はなく、列車はTATダイヤグラムで指定したときだけ信号で停車します。簡易制御の列車は信号を通過します。速い列車が遅い列車に追いつくと、すぐ後ろで非常停止し、そのまま後に続きます。三灯式と入替信号は同じように動作するので、外観で選んでください。', '架線柱などの装飾的な構造物は列車に影響せず、それだけで列車の運行は始まりません。'], links: ['trains'] },
      { id: 'roads', title: '道路と踏切', body: ['付属の道路から種類を選び、X軸かY軸に沿ってまっすぐ道路を指定します。両端は同じ高さで、始点の高さはそこに見えている道路・線路・地面から決まります。高架や地下に作るには高さを入力します。', '曲がる道路を作るには、まずクリックして始点を決め、Shiftキーを押しながらクリックして道路が通る中間点を追加します。各区間は直前の点からX軸かY軸に沿ってまっすぐ延びるため、道路は各点で直進するか90度曲がります。Shiftなしでクリックすると道路全体をまとめて建設し、始点をもう一度クリックするとループを閉じて建設します。中間点はShift+クリックで削除できます。点は最大10個です。', '道路は踏切で線路と交差でき、都市開発にも影響します。道路は工事した場所にだけでき、開発によって延びることはありません。', '道路 → 自動車では、駐車中の自動車・トラック・バスを道路のボクセルに飾りとして置けます。カタログで車種を選びます。各車両には右向き・左向きと、それぞれ両方の車線の種類があります。次に色を選び、道路を指します。車の向きは道路から決まります。自動車は無料で、動きません。自動車の下に踏切ができる線路や道路は、自動車を撤去するまで建設できません。別の自動車は置き換えられますが、踏切・架線柱・道路アクセサリは置き換えません。撤去ではその地点の自動車だけを取り除き、道路を撤去するとその上の自動車も撤去されます。'], links: ['city'] },
    ] },
    { id: 'stations', title: '駅と旅客', intro: '駅の利用には、使えるホーム、接続された駅舎、列車の運行が必要です。', sections: [
      { id: 'build', title: '駅を建設する', body: ['駅は駅舎と、それに接続したホームでできています。どちらも「駅」の作業で建設します。新しいホームは、ホームから8ボクセル以内で高さの差が1段以内にある駅舎か、ホームの真上・真下にある駅舎に自動的に接続します。', [
        'ホームの長さは1～100ボクセルです。ホームより長い列車はそのホームに停車しません。',
        'ホームには空きボクセルか、列車のいない通常の直線線路が必要です。曲線、分岐、特殊線路には建設できません。',
        '狭いホーム（屋根付き・屋根なし）は1本の線路に沿います。広いホームは選んだ方向の右側に線路があり、必要なら左側にも2本目の線路を付けられます。',
        '高架や地下のホームは高さを入力して建設します。',
        '2本の線路の間の島式ホームは、それぞれの線路に狭いホームを背中合わせに建設して作ります。',
      ], 'ホームを調べると、名前、接続先、発車ベルを変更できます。ホームは駅舎か、すでに接続済みの別のホームに接続できます。未接続のホームには警告が表示され、列車は停車せずに通過します。', '跨線橋は外観だけのもので、ホームや駅を接続しません。先に通路を狭いホームと直角に交差させて設置し、次に通路の隣の狭いホームに階段を設置します。'], links: ['railway', 'trains'], screenshot: { file: 'platform-preview.png', width: 340, height: 175, caption: '既存のホームと、青緑色で囲まれた配置プレビュー。', alt: 'ゲームの地図上に、建設済みのホームと青緑色のホーム配置プレビューが表示されています。' } },
      { id: 'service', title: '旅客運行を始める', body: ['駅につながる線路に列車を配置して運行します。簡易制御では、列車は十分な長さのある接続済みのホームすべてに自動的に停車し、30分間停車します。停車する駅や時間を変えたいときだけTATダイヤグラムを割り当ててください。駅情報と駅一覧で需要、運行、現在の状態を確認できます。', '駅舎から10ボクセル以内にある完成した都市の建物が、その駅の乗客を生み出します。スタジアムは20ボクセル以内です。距離はホームではなく駅舎までで測ります。大きな建物は基準となる1つのボクセルから測るため、建物の一部が範囲内にあるだけでは足りないことがあります。1つの建物の乗客は、近くの駅最大4つに分かれます。', '建物が生み出す乗客は、その時間に建物を出る外出人口で、接続している駅に分けられます。各駅の取り分には建物の下の地価と建物の大きさによる上限があるため、地価の低い土地では人口が多くても、地価が上がるまで乗客はあまり増えません。スタジアムの取り分には上限がありません。', '駅情報には「現在の需要」と「実際の待ち客数」が表示されます。待ち客数は、現在の需要からすでに乗車した人数を引いた数です。発車する列車は待ち客の約30%を乗せます。この割合は列車の快適度で変わり、定員を超えません。運賃は乗車駅と降車駅の距離が長いほど高くなります。'], links: ['trains', 'city'] },
      { id: 'diagnose', title: '列車が停車しないとき', body: ['次の順に確認してください。', [
        'ホームは接続されていますか。未接続のホームには警告が表示されます。ホームを調べて接続先を選んでください。',
        'ホームは列車と同じかそれ以上の長さですか。',
        '列車はホームの線路を走っていますか。並行する線路や交差する線路ではありませんか。',
        '列車の運行設定はここで停車しますか。簡易制御は列車が収まる接続済みのホームすべてに停車します。TATダイヤグラムは規則で指定した場所だけに停車し、通過も設定できます。',
        '列車がほかの場所で止められていませんか。信号や分岐の経路でホームに来ないことがあります。',
      ], '駅情報の「停車・乗客の確認」でホームと列車を選ぶと、その列車がいま停車するか通過するか、その理由がわかります。停車しても乗客が乗らない場合は需要がゼロです。駅の到達範囲に完成した都市の建物があるか確認してください。'], links: ['trains', 'troubleshooting'] },
    ] },
    { id: 'trains', title: '列車とダイヤ', intro: '編成を購入し、経路に配置し、目的に合う運行設定を割り当てます。', sections: [
      { id: 'buy', title: '列車を購入・配置する', body: ['「列車」で車両カタログを開き、編成を確認して購入します。保有列車は適切な線路に配置し、撤去して再配置できます。選べる両数は車両によって異なり、100両まで自由に選べるものと、作者が決めた両数だけのものがあります。購入した編成はそのままで、併結や分割はできません。', '列車を配置するには、線路上で最後尾の位置を選びます。編成はそこから同じ高さの線路に沿って並びます。向きを逆にするには「配置方向を反転」をオンにします。プレビューを最新に保つため、確定する前に時間を一時停止してください。', '売却する前に列車を撤去します。撤去しても列車は手元に残り、収入はありません。売却では先に見積もりが表示されます。売却額は購入から1年以内なら価格の1/2、2年目は1/3、3年目は1/4というように下がります。走り始めたら「表示 → 列車の情報」で列車の情報を確認し、地図をその列車へ移動したり追跡したりできます。'], links: ['railway'] },
      { id: 'rules', title: '運行を設定する', body: ['列車はすべて運行設定に従って走ります。簡易制御は列車が収まる接続済みのホームすべてに停車し、30分間待ちます。TATダイヤグラムでは駅や信号ごとに、時刻に応じた停車、待機、通過、分岐の経路を設定できます。分岐でどの規則にも合わない場合、列車は標準の経路を進みます。', '運行設定を作って列車に割り当て、走行中に経路と駅の結果を確認してください。運行設定は列車とは別に名前変更、複製、管理できます。規則ファイルの読み込み、追加読み込み、書き出しもできます。', '駅のルールは、その駅のすべてのホームと両方向に共通です。ホームや方向ごとに変えたいときは、ホームの端から1ボクセル先にその方向を向いた信号を置き、信号に別のルールを設定します。信号は自分の向きに進む列車にだけ適用されます。たとえば駅を「発車 12:00」にし、反対方向を向いた信号を「発車 13:00」にします。駅に停車すると乗客は必ず降ります。乗客を降ろさずに列車を止めたいときは、駅を通過させて信号で停車させます。信号では乗客の乗り降りはありません。'], links: ['stations'] },
      { id: 'turning', title: '列車を折り返す', body: ['線路の終端に着いた列車はすぐに向きを変えて戻るため、機関車がけん引する列車はそのあと客車を押して走ります。機関車を先頭のままにするには、ループ線やデルタ線を通すか、直線上の駅や信号でTATの「反転折返」または「反転回送」を使います。これらは発車前に車両を並べ替えます。', '線路はマップの端まで延ばせます。マップの外へ出た列車は、しばらくすると向きを変えて戻ってきます。隣に並んでマップの端まで延びる線路があればそちらを、なければ同じ線路を使います。そのため、マップの端まで延びる複線はループ線のように使えます。'], links: ['railway', 'stations'] },
      { id: 'groups', title: '列車を整理する', body: ['グループで列車を整理でき、グループの中にグループを作ることもできます。運行設定を共有するには、グループに運行設定を割り当て、各列車を「グループの設定に従う」、下位グループを「親グループの設定に従う」にします。独自の運行設定を持つ列車は、別のグループへ移してもその設定のままです。グループは削除できません。', '列車情報には現在の走行と運行状態が表示されます。経路を直すときは、列車の操作から撤去や反転を行います。'], links: ['stations', 'troubleshooting'] },
    ] },
    { id: 'city', title: '都市と経営', intro: '交通の周囲を開発し、その結果を財務情報で確認します。', sections: [
      { id: 'buildings', title: '建設と開発', body: ['都市の建設作業から住宅、職場、農地、森林、特別な建物を選べます。設計を選んで地図上でポインターを動かすと、敷地の輪郭が追従し、建設できるかどうかが表示されます。クリックするとその場所に建設します。タッチ画面では場所をタップし、敷地を確認してから確定します。道路と駅は成長に影響します。', '都市は駅の周りで自動的にも発展します。「都市の発展を調整する」を参照してください。所有している土地には自動発展で建物が建ちません。建物と地価を調べると場所の状態がわかります。', '完成した建物を調べると、居住人口、地価、その時間の人の動きを示すメーターが表示されます。中央より左の赤いバーは外出で、建物を出て近くの駅の乗客になる人数です。右の緑のバーは流入で、建物に来る人数を参考として示します。長いほうのバーが人の動きの多い向きです。', '工事は平日の9時から18時（ゲーム内時刻）にだけ進みます。'], links: ['worlds', 'stations'] },
      { id: 'development', title: '都市の発展を調整する', body: ['都市は自動的に発展します。駅で乗客が降りるとその場所の地価が上がり、地価は隣のボクセルへ広がります。各駅は地価が高いほど広い範囲に新しい建物を呼び込みます。新しい建物の価格は、地価で決まる下限と、近くで降りた乗客の数で決まる上限の間になります。地価の高い土地にある安い建物は、より高い建物に建て替えられることがあります。', '「ゲーム → 設定 → 発展パラメータ調整」には、この発展を決める11の値が「地価」「発展度」「建物価格」の3つにまとめられています。各値の下の説明に、値を大きくするとどうなるかが書かれています。これらの値は世界のルールで、世界と一緒に保存されます。', '世界の自動発展を一時停止するには、パネル上部の「都市の発展を有効にする」をオフにして「適用」します。新しい建物は現れず、建て替えも行われません。地価の伝播は続き、すでに始まった建設現場は完成し、都市の建物は引き続き自分で建てられます。再びオンにすると発展が再開します。', '現在の値は全員が確認でき、変更を適用できるのはオーナーだけです。「適用」は11項目と発展の切り替えをまとめて置き換え、各値はシミュレーションが次にその値を使うときから有効になります。編集中に値が変わった場合は、「キャンセル」で現在の値を表示してから、もう一度編集してください。', '地価は一定の間隔で伝播し、その間隔はパネルに表示されます。間隔は世界で地価が初めて有効になったときの地価上昇補正係数から決まり、その後は変わりません。あとで補正係数を変えると、降りた乗客が加える地価の量だけが変わります。'], links: ['stations'] },
      { id: 'reports', title: '会計を読む', body: ['収支一覧、履歴、貸借対照表では収入、費用、資産を別の見方で確認できます。旅客運行、建設、取引の変化を追ってください。道路の建設費は原作の名称のまま「バス」の区分に計上されます。バスの運行はなく、道路 → 自動車で置く駐車中の自動車やバスも動きません。', '株式市場、子会社市場、銀行、通帳はそれぞれ別の財務操作です。取引を確定する前に見積もりを確認してください。銀行と株式市場の営業時間は平日の9時から17時までです。', 'ゲームオーバーはありません。資金がなくなると破産が通知され、ゲームを続けられるよう資金が追加されます。追加額はオーナーがゲーム設定の「破産」で選びます。この追加は売上には含まれません。'], links: ['saves'] },
      { id: 'stadium', title: 'スタジアムと試合', body: ['スタジアムは都市の施設として建設・管理できます。試合では旅客需要が発生し、適切な駅と列車で運べます。', '試合の輸送を計画するときはスタジアムと駅の両方を調べてください。'], links: ['stations'] },
    ] },
    { id: 'saves', title: '保存とマルチプレイヤー', intro: 'セッション中のマップは共有されます。保存と復元は権限のある操作です。', sections: [
      { id: 'save', title: '保存と復元', body: [
        'オーナーは「ゲーム → 保存と復元」を開きます。サーバーのスロットを選んで「スロットに保存」を押します。手元にも残すには「保存ファイルをダウンロード」を選びます。スロットの詳細では、保存日時、ミニマップ、サイズ、ゲーム内時刻、資金、列車数や駅数を確認できます。',
        'サーバーのセーブを開くには、スロットを選んで「スロットを読込」を押します。手元の FreeTrain Online のセーブは「保存ファイルをアップロード」で選ぶか、ゲーム画面にドロップします。確認画面を確認してから共有マップを置き換えます。復元したマップは全員に対して一時停止の状態で開きます。',
        'このリリースでは、現行の Save 15 形式の JSON ファイルを 256 MiB まで読み込めます。サーバーのバージョンに合ったバックアップを残してください。手元のファイルを開き直すときは、もう一度ファイルを選びます。ゲーム内で保存済みのマップを探すときは、サーバーのスロット一覧を使います。',
      ], links: ['troubleshooting'] },
      { id: 'import', title: 'FreeTrain EX Av のセーブを取り込む', body: [
        'オーナーは ExAV 0.4、0.6.x、安定版 2.1.1.12 の UC 形式の .ftgd または .ftgt を、64 MiB までアップロードまたはドロップできます。取り込みにはゲーム同梱の定義を使います。BZ 圧縮セーブ、.ftgd3、FreeTrain Ex、初代 FreeTrain のセーブは対象外です。元のファイルは手元に残してください。',
        'ファイルの確認後に、保持するものと省略するものの件数が表示されます。現在のマップを残すには先に保存し、内容を確認して「取り込む」を選びます。処理中は「キャンセル」か Escape で中止でき、置き換えが始まるとキャンセルできなくなります。',
        '地形と線路は保持されます。必要な定義が見つからない物や、それに依存する物（対応する車種がない列車など）は省略されることがあります。信号機を省略した箇所には普通の線路が残ります。発車ベルが見つからなければ同梱の既定ベルに置き換わることがあります。デスクトップ版の表示設定と選択中の音楽は引き継がれません。',
        '取り込み後は「取込レポート」を閉じる前に本文をコピーします。まず概要を読み、「読み込めなかったプラグイン」で名前、セット、ID、個数を確認します。「その他の削除」や「調整」で関連する変更を、継続動作に関する欄で取り込み後の違いを確認できます。すべての物を保持できた場合でも、既定値や、株式市場以外の乱数が新しく始まるといった違いが記載されることがあります。取り込んだマップを残すには、新しい FreeTrain Online のセーブをダウンロードします。',
      ], links: ['troubleshooting'] },
      { id: 'recovery', title: 'マップを復旧する', body: [
        'サーバーの再起動後は、マップとゲーム内時刻を確認します。通常は最後に成功した自動保存から復元され、一時停止した状態で開きます。異常終了時は、その保存以降の変更が失われることがあります。自動保存が拒否された場合はサーバー管理者に知らせ、スロットかダウンロード済みのバックアップから復元してください。スロット一覧に「自動保存」があり、読み込み可能であれば選んで復元できます。',
        '現行形式のファイルやスロットでも、内容が異なる場合は「コンテンツが変わったセーブを読み込む？」で確認します。サーバーは保存された物を ID で照合し、マップを読み込めるか検査します。必要な ID が見つからないか検査に失敗した場合は、表示できるレポートで原因を確認し、対応するコンテンツか別のバックアップを用意してください。検査に通り、読み込みを確定すると置き換わります。',
        '破損したファイルや未対応の形式は、マップを置き換える前に拒否されます。元のバックアップを残し、節目ごとに別のファイルをダウンロードしておきます。',
      ], links: ['troubleshooting'] },
      { id: 'roles', title: 'セッションを共有する', body: ['オーナーはマップと共有時間を管理します。オペレーターは許可された変更を行えます。オブザーバーは情報を調べられます。セッション画面で参加者と接続状態を確認できます。', '地図の位置、表示、言語、音楽と音の設定は各自のものです。共有マップへの変更は接続中の参加者にも表示されます。'], links: ['interface'] },
      { id: 'reconnect', title: '安全に再接続する', body: ['一時的に接続が切れると操作できなくなります。再接続を待ち、続ける前にマップと未確定のプレビューを確認してください。問題が続く場合はエラー詳細と報告情報を使ってください。'], links: ['troubleshooting'] },
    ] },
    { id: 'troubleshooting', title: 'トラブル対応と用語', intro: 'まず現在のメッセージ、選択した対象、セッション状態を確認します。', sections: [
      { id: 'problems', title: 'よくある確認事項', body: ['建設できない場合はプレビューの理由、選択したコンテンツ、土地や線路の接続、自分の権限を確認します。', 'セーブが拒否された場合は形式、ルール、必要なパックを導入済みのものと比べます。列車が停車しない場合は駅とダイヤの確認手順をたどります。'], links: ['saves', 'stations'] },
      { id: 'media', title: '画像や音が読み込めないとき', body: ['物が占める各ボクセルに赤い×印が出る場合、このブラウザーで画像が読み込めていません。その物は引き続き選択できます。読み込めない音は無音になります。', 'ゲームメニューの「ヘルプ」にある「プラグイン一覧」を開き、「読み込めなかった画像と音」でセット、プラグイン、コントリビューション、ファイル、原因を確認します。ページを再読み込みすると取得を再試行します。ExAV セーブの取り込みで省略された物は「取込レポート」で確認します。'], links: ['saves'] },
      { id: 'report', title: '問題を報告する', body: ['問題はGitHubにあるFreeTrain Onlineの課題管理（Issues）に報告してください。先に既存の課題を検索し、同じ問題があればその課題に情報を追加してください。', [
        '1件の報告には1つの問題だけを書いてください。',
        '問題をもう一度起こせるか試し、操作手順、期待した結果、実際に起きたことを書いてください。',
        'エラーメッセージが表示された場合は、その詳細を開いて報告にコピーしてください。ビルドとセッションの情報が含まれ、保存したマップは含まれません。',
        '表示や配置の問題にはスクリーンショットを添付してください。',
        '取込レポートや読み込めなかった画像と音の一覧があれば、関係する行を添えてください。導入している追加プラグインと、それを外しても問題が起きるかを書いてください。',
      ]], external: { href: issueTracker, label: '課題管理を開く' }, links: ['interface'] },
      { id: 'terms', title: '用語', body: [[
        'ボクセル: マップ空間の立方体1つ分。位置、長さ、距離はボクセル単位で数えます。',
        '高さ: ボクセルの高さの段。マップの段数は作成時に決まります。',
        '高さ表示: 選んだ段より上をすべて隠す表示。地下や高い建物の陰を見たり工事したりできます。',
        '高架: 地面に接していない線路や構造物。',
        '分岐: 線路が2つの経路に分かれる場所。',
        'ホーム: 駅舎につながる線路脇の停車場所。',
        '駅: 駅舎と、それに接続したホーム。',
        '駅の到達範囲: 駅が需要を受け取る範囲。',
        '運行設定: 列車またはグループに割り当てる走行規則。簡易制御かTATダイヤグラムのどちらか。',
        '信号: 駅と同じようにTATダイヤグラムの規則を適用できる線路上の場所。',
        '回送: 乗客を乗せずに列車を走らせること。',
        '雛壇: 斜面の土地を1段盛り上げて作った平らなボクセル。',
        '切り通し: 低い尾根を水平に抜けるため、斜面のボクセルを削って作った平地。',
        'プラグイン: 建物、車両などのコンテンツのまとまり。「ゲーム → プラグイン一覧」で使用中のプラグインとコンテンツセットを確認できます。',
      ]], links: ['trains', 'stations', 'city'] },
    ] },
  ],
};

export const attribution = {
  en: 'Adapted from the historical FreeTrain manual and later online manuals. The game’s About, Credits and License views list contributors and bundled notices.',
  ja: '歴史的な FreeTrain マニュアルと後年のオンラインマニュアルを参考に改稿しました。貢献者と付属コンテンツの告知はゲーム内の「このゲームについて」「貢献者」「法的条項」にあります。',
};
