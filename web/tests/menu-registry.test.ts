// P9-03: the Game menu, tool strip and shortcuts against the source menu bar (MAN-A01).
import { fleetStrip, menuBar, menuGroups, menuItem, menuShortcut, panels, activeStripItem, toolAvailability, toolbarMenu, tools, toolStrip, registry } from '../src/lib/game-ui.ts';
import { messages } from '../src/lib/localization.ts';
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };
import fixtures from '../../doc/parity/workflow-fixtures.json' with { type: 'json' };

const record = delivery.slices['P9-03'];
// The icon components are Svelte files; their names are read from the source.
const iconNames = [...Deno.readTextFileSync(new URL('../src/ToolIcon.svelte', import.meta.url)).matchAll(/name === '(\w+)'/g)].map(m => m[1]).concat(['pole', 'garage', 'tunnel', 'girder', 'bridge']);
const isIcon = (icon: string) => iconNames.includes(icon);
const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };

Deno.test('menu groups follow the ExAV menu bar and the recorded source order', () => {
  same(menuGroups.map(g => g.id), ['file', 'view', 'rail', 'road', 'construction', 'settings', 'help'], 'merge orders 0–6');
  same(menuGroups.map(g => ({ group: g.id, sources: g.items.flatMap(i => i.sources) })),
    record.menu.map(g => ({ group: g.group, sources: g.sources.map(s => s.source) })), 'production menu equals workflow-delivery.json');
  const all = menuGroups.flatMap(g => g.items.flatMap(i => i.sources));
  if (new Set(all).size !== all.length) fail('A source item appears twice');
});

// P9-03-A15 (owner direction 25 December): labels follow the source text without its mnemonic, dots and (仮).
Deno.test('menu items carry the ExAV menu labels', () => {
  const plain = (s: string) => s.replace(/\(&\w\)|&\(\w\)|&|\.\.\.|（仮）|\(仮\)/g, '');
  // Leave game keeps the shared world running; terrain is named after 地形操作; About names this game; folds join two names.
  const own: Record<string, string> = { menuQuit: 'ゲームから退出', menuItem_terrain: '地形操作', menuItem_About: 'FreeTrain Onlineについて',
    MenuItem_File_Open: '開く・保存', menuItem_land: '地表・土地売買', menuItem_music: '音楽・効果音', 'port:view': '表示', 'port:bulldoze': '撤去', 'port:download-map': 'マップ全体の画像を保存',
    'plugins/SpeedLimit/MenuContributionImpl.cs#0': '速度制限' }; // The submenu's own name; the record holds its items.
  for (const group of record.menu) for (const { source, fixtureText } of group.sources as { source: string; fixtureText: string | null }[]) {
    const item = menuItem(source)!;
    if (item.sources[0] !== source) continue; // Folded into the first source's item (P9-03-A14).
    same(messages.ja[item.labelKey], own[source] ?? plain(fixtureText ?? fail(`No source text for ${source}`)), source);
  }
});

Deno.test('four launchers hold the seven source menus once each, in source order (owner direction)', () => {
  same(menuBar.map(b => b.id), ['game', 'view', 'rail', 'construction'], 'launchers');
  const order = menuGroups.map(g => g.id);
  same(menuBar.flatMap(b => b.groups).sort(), [...order].sort(), 'every source menu once');
  for (const b of menuBar) same(b.groups, [...b.groups].sort((x, y) => order.indexOf(x) - order.indexOf(y)), `${b.id} keeps merge order`);
  same(menuBar.map(b => b.groups), [['file', 'settings', 'help'], ['view'], ['rail'], ['road', 'construction']], 'grouping');
  for (const b of menuBar) if (!messages.en[b.labelKey]?.trim() || !messages.ja[b.labelKey]?.trim()) fail(`Missing launcher label ${b.labelKey}`);
});

Deno.test('every menu label exists in English and Japanese and every target is a delivered destination', () => {
  for (const group of menuGroups) {
    for (const key of [group.labelKey, ...group.items.map(i => i.labelKey)]) {
      if (!messages.en[key]?.trim() || !messages.ja[key]?.trim()) fail(`Missing label ${key}`);
    }
    for (const item of group.items) {
      const target = item.target;
      if (target.kind === 'tool' && !tools.some(t => t.id === target.tool)) fail(`Unknown tool ${target.tool}`);
      if (target.kind === 'panel' && !(target.panel in panels)) fail(`Unknown panel ${target.panel}`);
      if (target.kind === 'tool' && target.entry && target.entry.tool !== target.tool) fail(`Entry for another task: ${item.sources[0]}`);
      const pages: Record<string, string[]> = { fleet: ['owned', 'purchase', 'controllers'], shares: ['market', 'holdings', 'news'] };
      if (target.kind === 'panel' && target.tab && !pages[target.panel]?.includes(target.tab)) fail(`${target.panel} has no page ${target.tab}`);
    }
  }
  // Every panel the old flat menu offered is still reachable from the menu.
  for (const id of Object.keys(panels)) {
    // The inspector opens from the map; Session from the command bar's players button (owner direction 9 December).
    if (id === 'inspector' || id === 'session') continue;
    if (!menuGroups.some(g => g.items.some(i => i.target.kind === 'panel' && i.target.panel === id))) fail(`Panel ${id} lost its menu item`);
  }
  // Every panel has a whole-panel item (the toggle launcher), named after it except where ExAV's
  // menu and window names differ (P9-03-A15: 銀行 opens 銀行窓口, 証券会社 opens 株式市場).
  const menuNames: Record<string, string> = { bank: 'menuBank', shares: 'menuSecurities' };
  for (const [id, label] of Object.entries(panels)) {
    if (id === 'inspector' || id === 'fleet' || id === 'session') continue;
    if (!menuGroups.some(g => g.items.some(i => i.target.kind === 'panel' && i.target.panel === id && !i.target.tab && i.labelKey === (menuNames[id] ?? label)))) fail(`Panel ${id} has no launcher item`);
  }
});

Deno.test('every task has a menu item opening the same task (MAN-A01)', () => {
  for (const tool of tools) {
    if (tool.id === 'inspect') continue; // The default state; Escape and the strip return to it.
    const source = (toolbarMenu as Record<string, string>)[tool.id] ?? fail(`No menu equivalent for ${tool.id}`);
    const item = menuItem(source) ?? fail(`Missing menu item ${source}`);
    // P9-03-A14: the stadium folds into City buildings, whose catalog holds it.
    const opens = tool.id === 'stadium' ? 'city' : tool.id;
    if (item.target.kind !== 'tool' || item.target.tool !== opens) fail(`${source} opens another task than ${opens}`);
    if (!registry[tool.id === 'build' ? 'rail' : tool.id === 'remove' ? 'demolish' : tool.id]) fail(`Unregistered ${tool.id}`);
  }
  const trains = menuItem(toolbarMenu.fleet)!;
  if (trains.target.kind !== 'panel' || trains.target.panel !== 'fleet') fail('Trains button lacks its menu equivalent');
  // The recorded source toolbar equivalence names the same production items.
  for (const pair of record.toolbar) {
    if (!pair.menu) continue;
    const item = menuItem(pair.menu) ?? fail(`Recorded menu ${pair.menu} missing`);
    const port = pair.port;
    if (port === 'fleet') { if (item.target.kind !== 'panel' || item.target.panel !== 'fleet') fail(pair.toolbar); }
    else if (item.target.kind !== 'tool' || item.target.tool !== port) fail(`${pair.toolbar} → ${port}`);
  }
});

// Owner direction 29 December 2026: each strip button holds a group of related tasks.
Deno.test('the tool strip groups every task, and a group opens with its first task', () => {
  same(toolStrip.map(b => [b.id, ...b.items.slice(1).map(i => i.id)]), [
    ['inspect'],
    ['build', 'slope', 'bridge', 'girder', 'tunnel', 'garage'], ['stationary', 'signal', 'speed', 'pole'],
    ['road', 'accessory', 'car'], ['station', 'platform', 'passage'], ['land', 'fence', 'landTrade'], ['city', 'stadium'], ['terrain'], ['remove'],
  ], 'strip groups');
  const held = toolStrip.flatMap(b => b.members);
  if (new Set(held).size !== held.length) fail('A task sits under two strip buttons');
  same([...held].sort(), tools.map(t => t.id).sort(), 'every task has a place in the strip');
  const ids = toolStrip.flatMap(b => b.items.map(i => i.id));
  if (new Set(ids).size !== ids.length) fail('Duplicate strip item');
  for (const b of toolStrip) {
    same(b.members[0], b.id, `${b.id} opens its own task`);
    for (const i of [b, ...b.items]) {
      if (!messages.en[i.label] || !messages.ja[i.label]) fail(`Unlabelled strip button ${i.id}`);
      if (!isIcon(i.icon)) fail(`${i.id} has no icon`);
    }
    for (const i of b.items) {
      // An item announces the letter that opens exactly it; a page of a task has none.
      if (i.entry ? i.shortcut !== undefined || i.entry.tool !== i.tool : tools.find(t => t.id === i.tool)?.shortcut !== i.shortcut) fail(`${i.id} announces a foreign shortcut`);
    }
  }
  const letters = tools.map(t => t.shortcut);
  if (new Set(letters).size !== letters.length) fail('Duplicate letter shortcut');
});

Deno.test('a group shows the open task, or the open page of a task with several', () => {
  const group = (id: string) => toolStrip.find(b => b.id === id)!;
  same(activeStripItem(group('stationary'), 'signal')?.id, 'signal', 'task');
  same(activeStripItem(group('build'), 'road'), undefined, 'foreign task');
  for (const [page, id] of [['building', 'station'], ['platform', 'platform'], ['passage', 'passage'], [undefined, 'station']] as const)
    same(activeStripItem(group('station'), 'station', page)?.id, id, `station ${page}`);
  for (const [page, id] of [['cover', 'land'], ['removeCover', 'land'], ['bulldoze', 'land'], [undefined, 'land'], ['fence', 'fence'], ['buy', 'landTrade'], ['sell', 'landTrade']] as const)
    same(activeStripItem(group('land'), 'land', page)?.id, id, `land ${page}`);
});

// P9-03-A12: ExAV's three train toolbar buttons, in toolbar order, each opening the
// Trains page of the Rail menu item that shares its source command.
Deno.test('the train buttons open the pages of their Rail menu items', () => {
  same(fleetStrip.map(b => b.tab), ['owned', 'purchase', 'controllers'], 'train button order');
  const page = (source: string) => { const t = menuItem(source)?.target; return t?.kind === 'panel' && t.panel === 'fleet' ? t.tab : undefined; };
  same(page('menuItem_TrainPlacement'), fleetStrip[0].tab, '車両設置');
  same(page('menuItem_TrainTrading'), fleetStrip[1].tab, '車両売買');
  same(page('{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}'), fleetStrip[2].tab, 'ダイアグラム設定');
  same(fleetStrip.map(b => messages.ja[b.label]), ['車両設置', '車両売買', 'ダイアグラム設定'], 'source tooltips');
  for (const b of fleetStrip) if (!messages.en[b.label]) fail(`Unlabelled train button ${b.tab}`);
});

// P9-03-A14 (owner direction 9 December): items that opened the same task or panel fold into one.
Deno.test('folded source items share one item that opens their task or panel as it is', () => {
  const folded: [readonly string[], string, string][] = [
    [['{533F5EF1-2E97-46aa-A231-49BB0D2A724D}', 'menuItem_trainTracking'], 'panel', 'trains'],
    [['menuItem_Platform', 'menuItem_stationPassageway'], 'tool', 'station'],
    [['#0', '#1', '#2'].map(i => 'plugins/SpeedLimit/MenuContributionImpl.cs' + i), 'tool', 'speed'],
    [['plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs', 'plugins/jp.co.tripod.chiname.lib.halfvoxel/MenuContributionImpl.cs',
      'plugins/org.kohsuke.freetrain.soccerStadium/src/ContributionImpl.cs'], 'tool', 'city'],
    [['menuItem_terrain', 'plugins/foobarbazer.Mountain2/src/Mountain2Contribution.cs',
      'plugins/org.kohsuke.freetrain.terrain.terrace/src/TerraceContributionImpl.cs'], 'tool', 'terrain'],
    [['menuItem_land', 'menuItem_landProperty'], 'tool', 'land'],
    [['menuItem_option', 'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs'], 'panel', 'settings'],
    [['port:view', 'plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs#hide'], 'panel', 'view'],
  ];
  for (const [sources, kind, id] of folded) {
    const item = menuItem(sources[0]) ?? fail(`Missing ${sources[0]}`);
    same(item.sources, sources, `${id} sources`);
    same(item.target, kind === 'tool' ? { kind, tool: id } : { kind, panel: id }, `${id} target`);
  }
  // No item opens a source mode: the task or panel offers it (P9-03-A14).
  for (const g of menuGroups) for (const i of g.items) if (i.target.kind === 'tool' && i.target.entry) fail(`${i.sources[0]} opens a mode`);
  // One map view per page (P9-D007): View → Map is gone; Ctrl+M still focuses the map.
  if (menuItem('MenuItem_OpenMap')) fail('View → Map is shown');
  // Owner direction 14 December: the map navigation's height-cut button replaces both height-cut items.
  for (const source of ['menuItem_heightCut', 'menuItem_heightCutWnd']) if (menuItem(source)) fail(`${source} is shown`);
});

Deno.test('menu pages match the source dialogs they replace', () => {
  const entry = (source: string) => { const t = menuItem(source)?.target; return t?.kind === 'panel' ? t.tab : undefined; };
  same(['menuItem_TrainPlacement', 'menuItem_TrainTrading', '{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}'].map(entry), ['owned', 'purchase', 'controllers'], '車両');
  same(entry('{25FBD928-C82D-4EB3-C477-D08AC8A5504F}'), 'holdings', '保有株式一覧');
});

Deno.test('Ctrl+Q and Ctrl+M are the only shortcuts, as in ExAV', () => {
  const source = fixtures.groups.menus.cases.find(c => c.id === 'shortcuts')!.expected.source as { shortcuts: { keys: string; item: string }[] };
  same(source.shortcuts.map(s => [s.keys, s.item]), [['CtrlQ', 'menuQuit'], ['CtrlM', 'MenuItem_OpenMap']], 'fixture shortcuts');
  // Ctrl+M has no item since View → Map went (P9-03-A14); the chord still focuses the map.
  same(menuGroups.flatMap(g => g.items.filter(i => i.shortcut).map(i => [i.sources[0], i.shortcut])), [['menuQuit', 'Control+Q']], 'no other item shortcut');
  const key = (code: string, mods: Partial<Record<'ctrlKey' | 'metaKey' | 'altKey' | 'shiftKey' | 'isComposing', boolean>> = {}) =>
    menuShortcut({ code, ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, isComposing: false, keyCode: 0, ...mods } as KeyboardEvent);
  same([key('KeyQ', { ctrlKey: true }), key('KeyM', { ctrlKey: true })], ['Control+Q', 'Control+M'], 'Ctrl chords');
  // Physical key: a non-Latin layout still reaches the same chord.
  same([key('KeyQ'), key('KeyQ', { metaKey: true }), key('KeyQ', { ctrlKey: true, shiftKey: true }), key('KeyQ', { ctrlKey: true, altKey: true }),
    key('KeyQ', { ctrlKey: true, metaKey: true }), key('KeyQ', { ctrlKey: true, isComposing: true }), key('KeyW', { ctrlKey: true })],
    [undefined, undefined, undefined, undefined, undefined, undefined, undefined], 'browser and IME chords stay native');
});

Deno.test('tool availability is shared by the strip, its shortcuts and the menu', () => {
  const mixed = { railway: true, terrain: true, reference: true, roadAccessories: true }, reference = { ...mixed, railway: false, terrain: false };
  const bundled = { ...mixed, roadAccessories: false };
  same(toolAvailability('station', reference, false), 'hidden', 'railway task in a reference world');
  same(toolAvailability('terrain', reference, false), 'disabled', 'terrain without terrain');
  same(toolAvailability('remove', reference, false), 'disabled', 'reference removal');
  same(toolAvailability('build', reference, false), 'enabled', 'spatial target in a reference world');
  same(toolAvailability('station', mixed, true), 'disabled', 'blocked (Observer or pending)');
  same(toolAvailability('inspect', mixed, true), 'enabled', 'Inspect stays available');
  same(tools.map(t => toolAvailability(t.id, mixed, false)).every(a => a === 'enabled'), true, 'mixed world');
  same(tools.filter(t => toolAvailability(t.id, bundled, false) === 'hidden').map(t => t.id), ['accessory'], 'no enabled pack supplies a road accessory');
});
