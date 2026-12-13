export type Locale = 'en' | 'ja';
// A body entry is a paragraph, or an array of strings shown as a bulleted list.
export type Section = { id: string; title: string; body: (string | string[])[]; links?: string[]; screenshot?: { file: string; width: number; height: number; caption: string; alt: string } };
export type Chapter = { id: string; title: string; intro: string; sections: Section[] };

export const chapters: Record<Locale, Chapter[]> = {
  en: [
    { id: 'interface', title: 'Interface and controls', intro: 'Start with the map, then choose a task. The menus and tool strip lead to the same game actions.', sections: [
      { id: 'map', title: 'Move around the map', body: ['Drag the map to pan. Use the map controls to zoom, turn the view, or change the height cut. The minimap helps you return to a place quickly.', 'Select an object to inspect it. Ctrl+M moves keyboard focus to the map. To follow a train, open View → Train information, choose the train and press Follow train.'], links: ['worlds', 'railway'] },
      { id: 'tasks', title: 'Choose and review a task', body: ['Choose a construction or management task from the menu or tool strip. A task card describes what to select on the map and shows a preview before a shared change is committed.', 'The catalog lets you choose a design or vehicle. Available choices depend on the world and installed content. Cancel a preview if the placement is not what you intended.'], links: ['railway', 'trains'] },
      { id: 'time', title: 'Time, appearance and preferences', body: ['The time controls pause, resume, step and change the shared simulation speed when your role permits it. View settings such as day and night, drawing range, minimap and labels affect your own display.', 'Game settings include language, sound effects and message presentation. These local preferences do not change another player’s view.'], links: ['saves'] },
    ] },
    { id: 'worlds', title: 'Worlds and terrain', intro: 'Create a world, shape its ground and prepare space for transport and development.', sections: [
      { id: 'create', title: 'Create a world', body: ['Game → New world offers an empty world, a generated landscape or a heightmap upload. Review dimensions, water and the preview before the Owner confirms the new world.', 'A new world replaces the current shared world. Save a copy first when you want to keep the current one.'], links: ['saves'] },
      { id: 'terrain', title: 'Shape terrain', body: ['Terrain tools raise, dig and repair ground; the rectangle and terrace controls help work across larger areas. The preview shows legal targets and the result before you confirm.', 'A height cut changes what is visible, not the terrain itself. Ground cover, forests, fields, creeks and fences are separate land tools.'], links: ['city', 'railway'], screenshot: { file: 'raise-terrain.png', width: 230, height: 155, caption: 'Raising terrain corners on the map.', alt: 'Two raised terrain corners and a selected corner on the game map.' } },
      { id: 'land', title: 'Land and removal', body: ['Inspect land value before buying or selling land. Construction, ownership and development can affect its value.', 'Use the relevant remove tool for track, structures or ground cover. Check the preview: nearby rails, stations and slopes may restrict a change.'], links: ['city'] },
    ] },
    { id: 'railway', title: 'Railway construction', intro: 'Plan connected track first, then add the infrastructure that gives it a purpose.', sections: [
      { id: 'track', title: 'Lay and remove track', body: ['Choose Track, select a design and mark the route on the map. The preview shows whether the route is legal. Ordinary track is laid as soon as you finish a legal route; other construction and removal wait for you to confirm the preview. Slopes, bridges, tunnels and crossings have their own construction choices.', 'To lay a route with bends, click to set the start, on existing track or at ground level. Then hold Shift and click on the map to add each node the track should pass through; the preview follows the pointer. Finally, click without Shift to set the end and lay the whole route. Shift-click a node to remove it, or click the start again to close a loop. A route can have up to 10 nodes.', 'Use the track removal task to review the affected route. A supported structure or occupied track may need another change first.'], links: ['worlds', 'stations'], screenshot: { file: 'track-route-preview.png', width: 862, height: 490, caption: 'Start at A, mark bends at B and C, then finish at D.', alt: 'Existing track ends at A. A teal planned route passes through B and C to D on the game map.' } },
      { id: 'equipment', title: 'Add railway equipment', body: ['Signals, speed limits, poles and other railway structures use their own tasks and catalogs. Their availability depends on the selected world and content.', 'A signal or speed limit affects train movement; decorative structures do not by themselves create a train service.'], links: ['trains'] },
      { id: 'roads', title: 'Roads and crossings', body: ['Choose a bundled road style and extend a road from a valid anchor. Roads can connect across railway crossings and influence city development.'], links: ['city'] },
    ] },
    { id: 'stations', title: 'Stations and passengers', intro: 'A station needs a usable platform, a connected building and a train service.', sections: [
      { id: 'build', title: 'Build a station', body: ['Place a platform beside track, then connect a station building. Platform forms and passage materials are chosen in their task cards. Inspect the result to see its station relationship.', 'A platform and its station building are separate objects. Review connections and access when a train does not serve the station.'], links: ['railway', 'trains'], screenshot: { file: 'platform-preview.png', width: 340, height: 175, caption: 'An existing platform and an outlined placement preview.', alt: 'A built platform beside a teal platform preview on the game map.' } },
      { id: 'service', title: 'Start passenger service', body: ['Place the train on track connected to a station and let it run. A train stops automatically at any station platform long enough for it, and waits there for 30 minutes; create a stopping rule only if you want to change where or how long it stops. The station information and station list show demand, service and current state.', 'Passenger demand depends on nearby producers, station reach and the service offered. A nearby building alone does not guarantee boarding.'], links: ['trains', 'city'] },
      { id: 'diagnose', title: 'When a train does not stop', body: ['Check track direction and connection, the train’s active controller, its stopping rule, platform access and the station information diagnosis.', 'Signals and routing can make a train wait away from the platform; inspect the train and its timetable before changing the station.'], links: ['trains', 'troubleshooting'] },
    ] },
    { id: 'trains', title: 'Trains and timetables', intro: 'Buy a formation, place it on a route and give it a controller that matches the service you want.', sections: [
      { id: 'buy', title: 'Buy and place trains', body: ['Open Trains to browse the vehicle catalog, review a formation and buy it. Owned trains can be placed on suitable track, withdrawn and placed again.', 'Direction matters at placement. Inspect the train after it starts moving: View → Train information shows its details and can move the map to it or follow it.'], links: ['railway'] },
      { id: 'rules', title: 'Set a service pattern', body: ['A controller can define stops, waits, junction choices and other running rules. Configure and assign it to a train; review the route and station results while the train runs.', 'Controllers can be renamed, copied and managed separately from trains. Rule files can be imported, appended or exported.'], links: ['stations'] },
      { id: 'groups', title: 'Organize trains', body: ['Use groups to organize trains and share an assigned controller where delegation applies. A train can also use its own controller.', 'Train information shows its current movement and service state. Withdraw or reverse a train through the available train actions when a route needs correction.'], links: ['stations', 'troubleshooting'] },
    ] },
    { id: 'city', title: 'City and economy', intro: 'Develop land around transport, then read the financial results of your decisions.', sections: [
      { id: 'buildings', title: 'Build and develop', body: ['City building tasks offer residences, workplaces, farms, forests and special structures. Choose a design and review its footprint before building. Roads and stations influence growth.', 'Development settings control automatic growth. Inspect buildings and land values to understand a location.'], links: ['worlds', 'stations'] },
      { id: 'reports', title: 'Read the accounts', body: ['The account summary, histories and balance sheet show different views of income, costs and assets. Use them to follow passenger service, construction and trading over time.', 'The stock market, subsidiary market, bank and bankbook are separate financial workflows. Review a quote before committing a transaction.'], links: ['saves'] },
      { id: 'stadium', title: 'Stadium and events', body: ['A stadium can be built and managed as a city property. Events create passenger demand that a suitable station and train service can carry.', 'Inspect the stadium and station together when planning event traffic.'], links: ['stations'] },
    ] },
    { id: 'saves', title: 'Saves and multiplayer', intro: 'The world is shared during a session. Save and restore operations are controlled actions.', sections: [
      { id: 'save', title: 'Save and restore', body: ['Game → Save and restore can download a save, check a file and restore a compatible world. Review the file’s format, rules and required content before replacing the current world.', 'An incompatible upload shows what it needs. Keep the original file and install or select matching content before trying again. Historical import and additional recovery paths are still being developed.'], links: ['troubleshooting'] },
      { id: 'roles', title: 'Share a session', body: ['The Owner manages the world and shared time. An Operator can make permitted changes; an Observer can inspect. The session view shows participants and connection state.', 'Map position, display appearance, language and sound settings are local. A shared world change is visible to other connected players.'], links: ['interface'] },
      { id: 'reconnect', title: 'Reconnect safely', body: ['A temporary disconnect pauses your ability to issue commands. Wait for reconnection, then check the world and any unfinished preview before continuing.', 'A rejected restore does not replace the current world. For a persistent problem, use the error details and report information.'], links: ['troubleshooting'] },
    ] },
    { id: 'troubleshooting', title: 'Troubleshooting and glossary', intro: 'Start with the current message, the selected object and the session state.', sections: [
      { id: 'problems', title: 'Common checks', body: ['If construction is unavailable, inspect the preview and its reason, the selected content, land or track connection, and your session role.', 'If a save is rejected, compare its format, rules and required packs with the installed set. If a train does not stop, work through the station and timetable checks.'], links: ['saves', 'stations'] },
      { id: 'report', title: 'Report a problem', body: ['Open Details on a real error message. The report includes build and session context that can help reproduce it. Describe the steps you took and what you expected.'], links: ['interface'] },
      { id: 'terms', title: 'Terms', body: [['Controller: the running rules assigned to a train or group.', 'Platform: the trackside stopping place connected to a station building.', 'Catchment: the area from which a station receives demand.']], links: ['trains', 'stations', 'city'] },
    ] },
  ],
  ja: [
    { id: 'interface', title: '画面と操作', intro: '地図を見てから作業を選びます。メニューとツールバーから同じ操作を始められます。', sections: [
      { id: 'map', title: '地図を移動する', body: ['地図をドラッグすると移動できます。地図の操作で拡大・縮小、回転、高さの表示範囲を変更できます。ミニマップは場所を探すときに役立ちます。', '対象を選ぶと情報を確認できます。Ctrl+M で地図にキーボードのフォーカスを移します。列車を追うには「表示 → 列車の情報」で列車を選び、「列車を追跡」を押します。'], links: ['worlds', 'railway'] },
      { id: 'tasks', title: '作業を選んで確認する', body: ['建設や管理の作業はメニューまたはツールバーから選びます。作業カードに地図で選ぶ対象と、共有する変更を確定する前のプレビューが表示されます。', 'カタログから設計や車両を選びます。選択肢はマップや導入済みコンテンツによって変わります。意図と違う配置は確定前に取り消してください。'], links: ['railway', 'trains'] },
      { id: 'time', title: '時間・表示・設定', body: ['権限があれば、時間の操作で共有シミュレーションの一時停止、再開、1ステップ進行、速度変更ができます。昼夜、描画範囲、ミニマップ、名前表示は自分の画面だけに適用されます。', 'ゲーム設定には言語、効果音、メッセージ表示があります。これらのローカル設定はほかの参加者の画面を変えません。'], links: ['saves'] },
    ] },
    { id: 'worlds', title: 'マップと地形', intro: 'マップを作成し、地形を整えて交通と開発の場所を用意します。', sections: [
      { id: 'create', title: 'マップを作成する', body: ['「ゲーム → 新しいマップ」では平地、生成地形、標高画像のアップロードを選べます。大きさ、水位、プレビューを確認してからオーナーが確定します。', '新しいマップは現在の共有マップを置き換えます。残したい場合は先に保存してください。'], links: ['saves'] },
      { id: 'terrain', title: '地形を整える', body: ['地形ツールで土地を上げ、掘り、修復できます。矩形と段丘の操作では広い範囲を扱えます。確定前にプレビューで対象と結果を確認します。', '高さの表示範囲は見え方だけを変え、地形そのものは変更しません。地表、森林、田畑、小川、柵は別の土地ツールです。'], links: ['city', 'railway'], screenshot: { file: 'raise-terrain.png', width: 230, height: 155, caption: '地図上で地形の角を上げます。', alt: 'ゲームの地図上に、上げた地形の角が二つと選択中の角が表示されています。' } },
      { id: 'land', title: '土地と撤去', body: ['土地を売買する前に地価を調べます。建設、所有、開発によって価値が変わることがあります。', '線路、建物、地表にはそれぞれの撤去ツールを使います。近くの線路、駅、斜面のために変更できない場合があるので、プレビューを確認してください。'], links: ['city'] },
    ] },
    { id: 'railway', title: '鉄道建設', intro: 'まず線路をつなぎ、次に運行に必要な設備を追加します。', sections: [
      { id: 'track', title: '線路を敷く・撤去する', body: ['線路を選び、設計を選択して地図上で経路を指定します。プレビューに建設可能かどうかが表示されます。通常の線路は有効な経路を指定し終えるとすぐに敷設され、それ以外の建設や撤去はプレビューを確認してから確定します。勾配、橋、トンネル、踏切には専用の選択肢があります。', '曲がる経路を敷くには、まず既設線路上か地面の高さでクリックして始点を決めます。次にShiftキーを押しながら地図をクリックし、線路が通る中間点を追加します。プレビューはポインターに追従します。最後にShiftなしでクリックすると終点が決まり、経路全体を敷設します。中間点はShift+クリックで削除でき、始点をもう一度クリックするとループを閉じます。点は最大10個です。', '線路の撤去では影響する経路を確認します。支えられている構造物や列車がある場合は、先に別の変更が必要なことがあります。'], links: ['worlds', 'stations'], screenshot: { file: 'track-route-preview.png', width: 862, height: 490, caption: 'Aから始め、B・Cで曲がり、Dを終点にします。', alt: '既存の線路がAで終わり、青緑色の予定経路がBとCを通ってDまで延びています。' } },
      { id: 'equipment', title: '鉄道設備を追加する', body: ['信号、速度制限、架線柱などはそれぞれの作業とカタログから選びます。使用できるものはマップとコンテンツによって変わります。', '信号と速度制限は列車の運行に影響します。装飾的な構造物だけでは列車の運行は始まりません。'], links: ['trains'] },
      { id: 'roads', title: '道路と踏切', body: ['付属の道路から種類を選び、有効な起点から道路を延ばします。道路は踏切で線路と交差でき、都市開発にも影響します。'], links: ['city'] },
    ] },
    { id: 'stations', title: '駅と旅客', intro: '駅の利用には、使えるホーム、接続された駅舎、列車の運行が必要です。', sections: [
      { id: 'build', title: '駅を建設する', body: ['線路のそばにホームを置き、駅舎を接続します。ホームの種類や跨線橋の材料は各作業カードで選びます。完成後に調べると駅との関係を確認してください。'], links: ['railway', 'trains'], screenshot: { file: 'platform-preview.png', width: 340, height: 175, caption: '既存のホームと、青緑色で囲まれた配置プレビュー。', alt: 'ゲームの地図上に、建設済みのホームと青緑色のホーム配置プレビューが表示されています。' } },
      { id: 'service', title: '旅客運行を始める', body: ['駅につながる線路に列車を配置して運行します。列車は十分な長さのある駅のホームに自動的に停車し、30分間停車します。停車する駅や時間を変えたいときだけ停車規則を設定してください。駅情報と駅一覧で需要、運行、現在の状態を確認できます。', '旅客需要は近隣の施設、駅の到達範囲、運行内容によって決まります。建物が近いだけで乗車するとは限りません。'], links: ['trains', 'city'] },
      { id: 'diagnose', title: '列車が停車しないとき', body: ['線路の方向と接続、列車の有効な運行設定、停車規則、ホームへの通行、駅情報の診断を確認します。', '信号や経路のため列車がホームの手前で待つこともあります。駅を変更する前に列車とダイヤを調べてください。'], links: ['trains', 'troubleshooting'] },
    ] },
    { id: 'trains', title: '列車とダイヤ', intro: '編成を購入し、経路に配置し、目的に合う運行設定を割り当てます。', sections: [
      { id: 'buy', title: '列車を購入・配置する', body: ['「列車」で車両カタログを開き、編成を確認して購入します。保有列車は適切な線路に配置し、引き上げて再配置できます。', '配置時の向きは重要です。走り始めたら「表示 → 列車の情報」で列車の情報を確認し、地図をその列車へ移動したり追跡したりできます。'], links: ['railway'] },
      { id: 'rules', title: '運行を設定する', body: ['運行設定には停車、待機、分岐などの規則を指定できます。設定して列車に割り当て、走行中に経路と駅の結果を確認してください。', '運行設定は列車とは別に名前変更、複製、管理できます。規則ファイルの読み込み、追加読み込み、書き出しもできます。'], links: ['stations'] },
      { id: 'groups', title: '列車を整理する', body: ['グループで列車を整理し、委譲が適用される場合は割り当てた運行設定を共有できます。列車ごとの運行設定も使えます。', '列車情報には現在の走行と運行状態が表示されます。経路を直すときは、使用可能な操作から引き上げや反転を行います。'], links: ['stations', 'troubleshooting'] },
    ] },
    { id: 'city', title: '都市と経営', intro: '交通の周囲を開発し、その結果を財務情報で確認します。', sections: [
      { id: 'buildings', title: '建設と開発', body: ['都市の建設作業から住宅、職場、農地、森林、特別な建物を選べます。設計を選び、建設前に敷地を確認します。道路と駅は成長に影響します。', '開発設定で自動的な成長を調整できます。建物と地価を調べると場所の状態がわかります。'], links: ['worlds', 'stations'] },
      { id: 'reports', title: '会計を読む', body: ['収支一覧、履歴、貸借対照表では収入、費用、資産を別の見方で確認できます。旅客運行、建設、取引の変化を追ってください。', '株式市場、子会社市場、銀行、通帳はそれぞれ別の財務操作です。取引を確定する前に見積もりを確認してください。'], links: ['saves'] },
      { id: 'stadium', title: 'スタジアムと試合', body: ['スタジアムは都市の施設として建設・管理できます。試合では旅客需要が発生し、適切な駅と列車で運べます。', '試合の輸送を計画するときはスタジアムと駅の両方を調べてください。'], links: ['stations'] },
    ] },
    { id: 'saves', title: '保存とマルチプレイヤー', intro: 'セッション中のマップは共有されます。保存と復元は権限のある操作です。', sections: [
      { id: 'save', title: '保存と復元', body: ['「ゲーム → 保存と復元」でセーブをダウンロードし、ファイルを検査して、互換性のあるマップを復元できます。置き換える前に形式、ルール、必要なコンテンツを確認してください。', '互換性のないファイルには必要な条件が表示されます。元のファイルを残し、一致するコンテンツを用意してから再試行してください。旧版の取り込みと追加の復旧経路は開発中です。'], links: ['troubleshooting'] },
      { id: 'roles', title: 'セッションを共有する', body: ['オーナーはマップと共有時間を管理します。オペレーターは許可された変更を行えます。オブザーバーは情報を調べられます。セッション画面で参加者と接続状態を確認できます。', '地図の位置、表示、言語、音の設定は各自のものです。共有マップへの変更は接続中の参加者にも表示されます。'], links: ['interface'] },
      { id: 'reconnect', title: '安全に再接続する', body: ['一時的に接続が切れると操作できなくなります。再接続を待ち、続ける前にマップと未確定のプレビューを確認してください。', '拒否された復元では現在のマップは置き換わりません。問題が続く場合はエラー詳細と報告情報を使ってください。'], links: ['troubleshooting'] },
    ] },
    { id: 'troubleshooting', title: 'トラブル対応と用語', intro: 'まず現在のメッセージ、選択した対象、セッション状態を確認します。', sections: [
      { id: 'problems', title: 'よくある確認事項', body: ['建設できない場合はプレビューの理由、選択したコンテンツ、土地や線路の接続、自分の権限を確認します。', 'セーブが拒否された場合は形式、ルール、必要なパックを導入済みのものと比べます。列車が停車しない場合は駅とダイヤの確認手順をたどります。'], links: ['saves', 'stations'] },
      { id: 'report', title: '問題を報告する', body: ['実際のエラーメッセージから「詳細」を開きます。報告には再現に役立つビルドとセッションの情報が含まれます。操作手順と期待した結果を書いてください。'], links: ['interface'] },
      { id: 'terms', title: '用語', body: [['運行設定: 列車またはグループに割り当てる走行規則。', 'ホーム: 駅舎につながる線路脇の停車場所。', '駅の到達範囲: 駅が需要を受け取る範囲。']], links: ['trains', 'stations', 'city'] },
    ] },
  ],
};

export const attribution = {
  en: 'Adapted from the historical FreeTrain manual and later online manuals. The game’s About, Credits and License views list contributors and bundled notices.',
  ja: '歴史的な FreeTrain マニュアルと後年のオンラインマニュアルを参考に改稿しました。貢献者と付属コンテンツの告知はゲーム内の「このゲームについて」「クレジット」「ライセンス」にあります。',
};
