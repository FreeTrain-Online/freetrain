import type { messages } from './localization.ts';
export type Tool = 'land' | 'city' | 'station' | 'inspect' | 'build' | 'remove' | 'terrain' | 'slope' | 'bridge' | 'girder' | 'tunnel' | 'garage' | 'signal' | 'pole' | 'stationary' | 'speed' | 'road' | 'car' | 'accessory';
export const panels = {
  newWorld: 'newWorld', inspector: 'selectionInspector', catalog: 'buildings', fleet: 'fleet', saves: 'saves', view: 'display',
  stations: 'stationList', trains: 'trainInformation', landValue: 'menuLandValue', settings: 'gameOptions', sound: 'soundAndMusic', development: 'developmentSettings', accounts: 'accountSummary', balance: 'balanceSheet', market: 'subsidiaryMarket', bank: 'bankCounter', bankbook: 'bankbook', shares: 'sharesMarket', session: 'session', help: 'playersManual',
} as const satisfies Record<string, keyof typeof messages.en>;
export type Panel = keyof typeof panels;

// Delivered commands and destinations only. Model/service own authorization.
type Availability = 'live' | 'mutation' | 'owner-save' | 'gate' | 'local';
type Descriptor = { labelKey: keyof typeof messages.en; icon: 'pointer' | 'rail' | 'cross' | 'window' | 'command' | 'switch'; availability: Availability } & (
  | { kind: 'tool'; tool: Tool }
  | { kind: 'panel'; panel: Panel }
  | { kind: 'menu'; menu: 'game' }
  | { kind: 'action'; destination: 'clock' | 'map' | 'tool-card' | Panel | 'session-gate' | 'replace-modal' | 'delete-modal' | 'credits-modal' | 'license-modal' | 'about-modal' | 'plugins-modal' | 'world-info-modal' }
  | { kind: 'switch'; destination: 'view' | 'settings' | 'sound' }
  | { kind: 'field'; destination: 'tool-card' | Panel | 'session-gate' }
);
const action = (labelKey: keyof typeof messages.en, destination: Extract<Descriptor, { kind: 'action' }>['destination'], availability: Availability): Descriptor =>
  ({ kind: 'action', labelKey, icon: 'command', destination, availability });
const field = (labelKey: keyof typeof messages.en, destination: Extract<Descriptor, { kind: 'field' }>['destination'], availability: Availability): Descriptor =>
  ({ kind: 'field', labelKey, icon: 'command', destination, availability });
export const registry = {
  land: { kind:'tool', tool:'land', labelKey:'landTask', icon:'rail', availability:'mutation' },
  city: { kind:'tool', tool:'city', labelKey:'cityTask', icon:'rail', availability:'mutation' },
  game: { kind: 'menu', menu: 'game', labelKey: 'game', icon: 'window', availability: 'live' },
  inspect: { kind: 'tool', tool: 'inspect', labelKey: 'inspectTool', icon: 'pointer', availability: 'live' },
  rail: { kind: 'tool', tool: 'build', labelKey: 'buildTool', icon: 'rail', availability: 'mutation' },
  road: { kind: 'tool', tool: 'road', labelKey: 'roadTask', icon: 'rail', availability: 'mutation' },
  // STRETCH-ROAD-CARS: ExAV's 自動車 form (DummyCars ControllerForm).
  car: { kind: 'tool', tool: 'car', labelKey: 'roadCarTask', icon: 'rail', availability: 'mutation' },
  // ExAV's 道路アクセサリ form (RoadAccessory ControllerForm).
  accessory: { kind: 'tool', tool: 'accessory', labelKey: 'roadAccessories', icon: 'rail', availability: 'mutation' },
  terrain: { kind: 'tool', tool: 'terrain', labelKey: 'terrainTool', icon: 'pointer', availability: 'mutation' },
  station: { kind: 'tool', tool: 'station', labelKey: 'stationTask', icon: 'rail', availability: 'mutation' },
  stationary: { kind: 'tool', tool: 'stationary', labelKey: 'stationaryTask', icon: 'rail', availability: 'mutation' },
  speed: { kind: 'tool', tool: 'speed', labelKey: 'speedTask', icon: 'rail', availability: 'mutation' },
  pole: { kind: 'tool', tool: 'pole', labelKey: 'poleTask', icon: 'rail', availability: 'mutation' },
  signal: { kind: 'tool', tool: 'signal', labelKey: 'signalTask', icon: 'rail', availability: 'mutation' },
  garage: { kind: 'tool', tool: 'garage', labelKey: 'garageTask', icon: 'rail', availability: 'mutation' },
  tunnel: { kind: 'tool', tool: 'tunnel', labelKey: 'tunnelTask', icon: 'rail', availability: 'mutation' },
  girder: { kind: 'tool', tool: 'girder', labelKey: 'girderTask', icon: 'rail', availability: 'mutation' },
  bridge: { kind: 'tool', tool: 'bridge', labelKey: 'bridgeTask', icon: 'rail', availability: 'mutation' },
  slope: { kind: 'tool', tool: 'slope', labelKey: 'slopeTask', icon: 'rail', availability: 'mutation' },
  demolish: { kind: 'tool', tool: 'remove', labelKey: 'removeTool', icon: 'cross', availability: 'mutation' },
  inspector: { kind: 'panel', panel: 'inspector', labelKey: 'selectionInspector', icon: 'window', availability: 'live' },
  catalog: { kind: 'panel', panel: 'catalog', labelKey: 'buildings', icon: 'window', availability: 'live' },
  stations: {kind:'panel',panel:'stations',labelKey:'stationList',icon:'window',availability:'live'},
  trains: {kind:'panel',panel:'trains',labelKey:'trainInformation',icon:'window',availability:'live'},
  // P9-12: ExAV's 地価の検査 controller window (LandValueInspector) with its pointed-location readout.
  landValue: {kind:'panel',panel:'landValue',labelKey:'menuLandValue',icon:'window',availability:'live'},
  'station-selection': field('stationSelect','stations','local'),
  'station-move': action('stationMove','stations','local'),
  'station-information': action('stationInformation','inspector','local'),
  'station-labels': {kind:'switch',labelKey:'stationNamesVisible',icon:'switch',destination:'view',availability:'local'},
  'station-label-font': field('stationNameFont','view','local'),
  'station-label-size': field('stationNameSize','view','local'),
  'station-label-color': field('stationNameColor','view','local'),
  fleet: { kind: 'panel', panel: 'fleet', labelKey: 'fleet', icon: 'window', availability: 'live' },
  newWorld: { kind: 'panel', panel: 'newWorld', labelKey: 'newWorld', icon: 'window', availability: 'owner-save' },
  saves: { kind: 'panel', panel: 'saves', labelKey: 'saves', icon: 'window', availability: 'live' },
  view: { kind: 'panel', panel: 'view', labelKey: 'display', icon: 'window', availability: 'live' },
  settings: { kind: 'panel', panel: 'settings', labelKey: 'gameOptions', icon: 'window', availability: 'live' },
  development: { kind: 'panel', panel: 'development', labelKey: 'developmentSettings', icon: 'window', availability: 'live' },
  accounts: { kind: 'panel', panel: 'accounts', labelKey: 'accountSummary', icon: 'window', availability: 'live' },
  // P8-21: ExAV's バランスシート menu item, computed (ECON-D007/D041/D042).
  balance: { kind: 'panel', panel: 'balance', labelKey: 'balanceSheet', icon: 'window', availability: 'live' },
  market: { kind: 'panel', panel: 'market', labelKey: 'subsidiaryMarket', icon: 'window', availability: 'live' },
  'market-mode': field('marketShow', 'market', 'local'),
  'market-go': action('marketGo', 'market', 'local'),
  'market-inspect': action('marketInspect', 'inspector', 'local'),
  'market-buy': action('marketBuy', 'market', 'mutation'),
  'market-sell': action('marketSell', 'market', 'mutation'),
  bank: { kind: 'panel', panel: 'bank', labelKey: 'bankCounter', icon: 'window', availability: 'live' },
  'bank-tab': field('bankCounter', 'bank', 'local'),
  'bank-loan-term': field('bankLoanTerm', 'bank', 'local'),
  'bank-loan-amount': field('bankLoanAmount', 'bank', 'local'),
  'bank-loan-max': action('bankMax', 'bank', 'local'),
  'bank-borrow': action('bankBorrow', 'bank', 'mutation'),
  'bank-repay-selection': field('bankLoans', 'bank', 'local'),
  'bank-repay-amount': field('bankRepayAmount', 'bank', 'local'),
  'bank-repay': action('bankRepay', 'bank', 'mutation'),
  'bank-deposit-term': field('bankDepositTerm', 'bank', 'local'),
  'bank-deposit-amount': field('bankDepositAmount', 'bank', 'local'),
  'bank-deposit-fill': action('bankOfFunds', 'bank', 'local'),
  'bank-deposit': action('bankDeposit', 'bank', 'mutation'),
  'bank-cancel-selection': field('bankDeposits', 'bank', 'local'),
  'bank-cancel-now': action('bankCancelNow', 'bank', 'mutation'),
  'bank-cancel-at-maturity': action('bankCancelAtMaturity', 'bank', 'mutation'),
  bankbook: { kind: 'panel', panel: 'bankbook', labelKey: 'bankbook', icon: 'window', availability: 'live' },
  'bankbook-tab': field('bankbook', 'bankbook', 'local'),
  'bankbook-counter': action('bankCounter', 'bank', 'local'),
  shares: { kind: 'panel', panel: 'shares', labelKey: 'sharesMarket', icon: 'window', availability: 'live' },
  'shares-page': action('sharesMarket', 'shares', 'local'),
  'shares-company': field('sharesCompany', 'shares', 'local'),
  'shares-sort': action('sharesCompany', 'shares', 'local'),
  'shares-chart-scale': field('sharesChart', 'shares', 'local'),
  'shares-tab': field('sharesMarket', 'shares', 'local'),
  'shares-units': field('sharesUnits', 'shares', 'local'),
  'shares-max': action('sharesMax', 'shares', 'local'),
  'shares-step': action('sharesUnits', 'shares', 'local'),
  'shares-buy': action('sharesBuy', 'shares', 'mutation'),
  'shares-sell': action('sharesSell', 'shares', 'mutation'),
  'shares-news-company': action('sharesNews', 'shares', 'local'),
  // A page of the Stock market panel (owner direction 27 December).
  holdings: { kind: 'panel', panel: 'shares', labelKey: 'sharesHoldings', icon: 'window', availability: 'live' },
  'holdings-selection': field('sharesCompany', 'shares', 'local'),
  'holdings-sort': action('sharesCompany', 'shares', 'local'),
  'holdings-counter': action('sharesTradingCounter', 'shares', 'local'),
  session: { kind: 'panel', panel: 'session', labelKey: 'session', icon: 'window', availability: 'live' },
  help: { kind: 'panel', panel: 'help', labelKey: 'playersManual', icon: 'window', availability: 'live' },
  credits: action('credits', 'credits-modal', 'local'), // Opened from About, in the game and the session gate.
  license: action('license', 'license-modal', 'local'), // Opened from About, in the game and the session gate.
  // P9-13: File → プラグイン一覧 (PluginListDialog) and Help → FreeTrain Ex Avについて (AboutDialog).
  plugins: action('menuInstalledPlugins', 'plugins-modal', 'local'),
  about: action('menuAbout', 'about-modal', 'local'),
  'world-info': action('worldInfo', 'world-info-modal', 'live'),
  run: action('run', 'clock', 'mutation'),
  pause: action('pause', 'clock', 'mutation'),
  'slope-direction': field('slopeDirection', 'tool-card', 'live'),
  'slope-x': field('slopeX', 'tool-card', 'live'),
  'slope-y': field('slopeY', 'tool-card', 'live'),
  'slope-level': field('slopeLevel', 'tool-card', 'live'),
  'slope-preview': action('slopeCheck', 'tool-card', 'live'),
  'slope-confirm': action('slopeConfirm', 'tool-card', 'mutation'),
  'rail-action': field('railAction', 'tool-card', 'mutation'),
  'rail-auto-level': field('railAutoLevel', 'tool-card', 'live'),
  'rail-route': field('railRouting', 'tool-card', 'live'),
  'rail-from-x': field('railFromX', 'tool-card', 'live'),
  'rail-from-y': field('railFromY', 'tool-card', 'live'),
  'rail-to-x': field('railToX', 'tool-card', 'live'),
  'rail-to-y': field('railToY', 'tool-card', 'live'),
  'rail-pick-from': action('railPickFrom', 'tool-card', 'live'),
  'rail-pick-to': action('railPickTo', 'tool-card', 'live'),
  'rail-preview': action('railCheck', 'tool-card', 'live'),
  'rail-level': field('buildLevel', 'tool-card', 'live'),
  'rail-shape': field('trackShape', 'tool-card', 'live'),
  'rail-alignment': field('snapDirection', 'tool-card', 'live'),
  'rail-anchor': action('useAnchor', 'tool-card', 'live'),
  'authoring-enter': action('enterAuthoring', 'tool-card', 'owner-save'),
  'authoring-exit': action('exitAuthoring', 'tool-card', 'owner-save'),
  'authoring-confirm': action('confirmAuthoringMode', 'tool-card', 'owner-save'),
  'authoring-species': field('authoringSpecies', 'tool-card', 'mutation'),
  'authoring-ground': field('forestGround', 'tool-card', 'mutation'),
  'authoring-preview': action('previewDecorations', 'tool-card', 'mutation'),
  'terrain-action': field('cornerAction', 'tool-card', 'mutation'),
  'terrain-paint-stop': action('paintStop', 'tool-card', 'live'),
  'terrain-preview': action('cornerCheck', 'tool-card', 'mutation'),
  'terrain-add-site': action('cornerAdd', 'tool-card', 'mutation'),
  'terrain-confirm': action('confirmTerrain', 'tool-card', 'mutation'),
  confirm: action('confirmTrack', 'tool-card', 'mutation'),
  'cancel-draft': action('cancelPreview', 'tool-card', 'live'),
  'rename-station': field('stationName', 'inspector', 'mutation'),
  'catalog-choice': field('selectedBuilding', 'catalog', 'live'),
  'height-cut': field('heightCut', 'view', 'live'),
  // P9-14: GlobalOptions.drawElectlicPoles and the port's speed-limit switch, local per browser (railway-display.ts).
  'speed-limits-visible': { kind: 'switch', labelKey: 'showSpeedLimits', icon: 'switch', destination: 'view', availability: 'local' },
  'poles-visible': { kind: 'switch', labelKey: 'showPoles', icon: 'switch', destination: 'view', availability: 'local' },
  // P9-06: local per-browser GlobalOptions.hideTrees for every role (P9-D009); drawBoundingBox is not ported (P9-06-A07).
  'hide-trees': { kind: 'switch', labelKey: 'showTrees', icon: 'switch', destination: 'view', availability: 'local' },
  // P9-05: local per-browser appearance choices for every role (P9-D003).
  'day-night': field('dayNight', 'view', 'local'),
  season: field('season', 'view', 'local'),
  'zoom-in': action('zoomIn', 'map', 'live'),
  'zoom-out': action('zoomOut', 'map', 'live'),
  'reset-camera': action('homeMap', 'map', 'live'),
  'find-train': action('findTrain', 'inspector', 'live'),
  'train-selection': field('trainSelect', 'trains', 'local'),
  'train-move': action('trainMove', 'trains', 'local'),
  'train-follow': action('trainFollow', 'trains', 'local'),
  // P9-07 minimap (P9-D002): local switch, collapse and click/keyboard centring.
  minimap: { kind: 'switch', labelKey: 'showMinimap', icon: 'switch', destination: 'view', availability: 'local' },
  'minimap-toggle': action('minimap', 'map', 'live'),
  'minimap-centre': action('minimap', 'map', 'live'),
  'train-labels': {kind:'switch',labelKey:'trainNamesVisible',icon:'switch',destination:'view',availability:'local'},
  'train-label-font': field('trainNameFont','view','local'),
  'train-label-size': field('trainNameSize','view','local'),
  'train-label-color': field('trainNameColor','view','local'),
  'train-color-template': field('trainColorTemplate','settings','local'),
  'train-color-copy': action('trainColorCopy','settings','local'),
  'train-color-export': action('trainColorExport','settings','local'),
  'train-color-apply': action('trainColorApply','settings','mutation'),
  // Owner direction 15 December 2026: one Music & sound effects panel holds 設定 → 音楽 and 設定 → 効果音, local per browser.
  sound: { kind: 'panel', panel: 'sound', labelKey: 'soundAndMusic', icon: 'window', availability: 'local' },
  // BGM (owner decision 15 December 2026, P9-D015): 音楽 as None, Ambient or Choose track, with a volume.
  music: field('music', 'sound', 'local'),
  'music-track': field('musicChooseTrack', 'sound', 'local'),
  'music-volume': field('musicVolume', 'sound', 'local'),
  // P9-09 (P9-D010, OWNER-SOUND-SWITCH-2026-12-08): 効果音 あり/なし, one local switch, default on, and its volume.
  'sound-effects': { kind: 'switch', labelKey: 'soundEffectsEnabled', icon: 'switch', destination: 'sound', availability: 'local' },
  'sound-volume': field('soundVolume', 'sound', 'local'),
  // P9-08 (P9-D005): ConfigDialog error-message style and the owner-directed news ticker switch; local per browser.
  // The display time went with the status line (OWNER-MESSAGE-TICKER-2026-12-08).
  'message-style': field('messageStyle', 'settings', 'local'),
  'news-ticker': { kind: 'switch', labelKey: 'showNewsTicker', icon: 'switch', destination: 'settings', availability: 'local' },
  // Local per browser for every role (smooth-trains.ts).
  'smooth-trains': { kind: 'switch', labelKey: 'smoothTrains', icon: 'switch', destination: 'settings', availability: 'local' },
  language: field('language', 'settings', 'local'), // Same control also belongs in every session gate.
  'color-scheme': field('colorScheme', 'settings', 'local'), // Also available before joining.
  'world-name': field('worldName', 'newWorld', 'owner-save'),
  'world-author': field('worldAuthor', 'newWorld', 'owner-save'),
  'world-h': field('worldH', 'newWorld', 'owner-save'),
  'world-v': field('worldV', 'newWorld', 'owner-save'),
  'world-z': field('worldZ', 'newWorld', 'owner-save'),
  'world-water': field('worldWater', 'newWorld', 'owner-save'),
  'world-defaults': action('sourceDefaults', 'newWorld', 'owner-save'),
  'preview-world': action('previewWorld', 'newWorld', 'owner-save'),
  'create-world': action('createWorld', 'replace-modal', 'owner-save'),
  'cancel-world': action('cancel', 'newWorld', 'owner-save'),
  'save-slot': field('saveSlot', 'saves', 'owner-save'),
  'write-new-save': action('saveNewSlot', 'saves', 'owner-save'),
  'write-save': action('saveGame', 'saves', 'owner-save'),
  'load-save': action('loadGame', 'saves', 'owner-save'),
  'delete-save': action('deleteSlot', 'saves', 'owner-save'),
  'confirm-delete-save': action('deleteSlot', 'delete-modal', 'owner-save'),
  'download-save': action('downloadSave', 'saves', 'owner-save'),
  'upload-save': field('uploadSave', 'saves', 'owner-save'),
  'replace-world': action('confirmLoad', 'replace-modal', 'owner-save'),
  reconnect: action('reconnect', 'session', 'live'),
  leave: action('leaveGame', 'session', 'live'), // Also offered by authenticated failure gates.
  connect: action('connect', 'session-gate', 'gate'),
  retry: action('retryNow', 'session-gate', 'gate'),
  'retry-leave': action('retryLeave', 'session-gate', 'gate'),
  reload: action('reload', 'session-gate', 'gate'),
} as const satisfies Record<string, Descriptor>;
export type ActionId = keyof typeof registry;


// Every task and its letter shortcut. The tool strip (toolStrip) groups some of them.
// Icons: a ToolIcon name (vector traces of ExAV's Toolbar.bmp, plus port-drawn ones for
// tasks without ExAV art) or a RailToolIcon variant.
export const tools = [
  { id: 'inspect', shortcut: 'I', label: registry.inspect.labelKey, icon: 'inspect' },
  { id: 'build', shortcut: 'T', label: registry.rail.labelKey, icon: 'track' },
  { id: 'road', shortcut: 'D', label: registry.road.labelKey, icon: 'road' },
  { id: 'bridge', shortcut: 'B', label: registry.bridge.labelKey, icon: 'bridge' },
  { id: 'slope', shortcut: 'S', label: registry.slope.labelKey, icon: 'slope' },
  { id: 'girder', shortcut: 'V', label: registry.girder.labelKey, icon: 'girder' },
  { id: 'station', shortcut: 'J', label: registry.station.labelKey, icon: 'station' },
  {id:'land',shortcut:'O',label:registry.land.labelKey,icon:'land'},
  {id:'city',shortcut:'C',label:registry.city.labelKey,icon:'buildings'},
  { id: 'stationary', shortcut: 'A', label: registry.stationary.labelKey, icon: 'accessory' },
  { id: 'speed', shortcut: 'L', label: registry.speed.labelKey, icon: 'speed' },
  { id: 'pole', shortcut: 'E', label: registry.pole.labelKey, icon: 'pole' },
  { id: 'car', shortcut: 'P', label: registry.car.labelKey, icon: 'car' },
  { id: 'accessory', shortcut: 'X', label: registry.accessory.labelKey, icon: 'roadAccessory' },
  { id: 'signal', shortcut: 'F', label: registry.signal.labelKey, icon: 'signal' },
  { id: 'garage', shortcut: 'H', label: registry.garage.labelKey, icon: 'garage' },
  { id: 'tunnel', shortcut: 'U', label: registry.tunnel.labelKey, icon: 'tunnel' },
  { id: 'terrain', shortcut: 'G', label: registry.terrain.labelKey, icon: 'terrain' },
  { id: 'remove', shortcut: 'R', label: registry.demolish.labelKey, icon: 'bulldozer' },
] as const satisfies readonly { id: Tool; label: keyof typeof messages.en; icon: string; shortcut: string }[];
export type ToolInfo = typeof tools[number];
const task = (id: Tool): ToolInfo => tools.find(t => t.id === id)!;

// Owner direction 29 December 2026: the tool strip holds groups. A group's button opens its
// first task and a horizontal toolbar of the group's tasks, and choosing one of them closes
// that toolbar. The groups follow ExAV's menus: Track and Railway accessories share the Rail
// menu's construction items (signals, speed limits, poles and the special rails were menu-only
// plugins there), Road the Road menu's, and Station, Land and Buildings the pages and designs
// their tasks combine. Every task's letter shortcut still opens that exact task. The bundled
// plugins declare no road accessory, so that task shows only while an enabled optional pack
// supplies one.
// P9-03-A12 (owner direction 8 December): ExAV's three train buttons (車両設置, 車両売買,
// ダイアグラム設定; toolbar order) open the Trains panel on the page their Rail menu items open
// (Owned trains, Buy trains, Diagrams). Since 30 December 2026 (owner direction) they are the
// toolbar of one Trains button after Inspect, which works like the groups of tasks below.
export const fleetStrip = [
  { tab: 'owned', label: 'trainPlacementTool', icon: 'trainPlacement' },
  { tab: 'purchase', label: 'trainTradingTool', icon: 'trainTrading' },
  { tab: 'controllers', label: 'trainDiagramTool', icon: 'trainDiagram' },
] as const satisfies readonly { tab: FleetTab; label: keyof typeof messages.en; icon: string }[];
// One choice of a strip group: a task, or a page of a task (`entry`).
export type StripItem = { id: string; tool: Tool; label: keyof typeof messages.en; icon: string; shortcut?: string; entry?: ToolEntry };
export type StripButton = { id: string; label: keyof typeof messages.en; icon: string; shortcut?: string; items: readonly StripItem[]; members: readonly Tool[] };
const item = (id: Tool): StripItem => { const t = task(id); return { id, tool: id, label: t.label, icon: t.icon, shortcut: t.shortcut }; };
// A group takes its button's name, icon and letter from the task the button opens.
const strip = (...items: StripItem[]): StripButton => {
  const [{ id, icon, shortcut }] = items;
  return { id, label: task(items[0].tool).label, icon, shortcut, items, members: [...new Set(items.map(i => i.tool))] };
};
export const toolStrip: readonly StripButton[] = [
  strip(item('inspect')),
  strip(item('build'), item('slope'), item('bridge'), item('girder'), item('tunnel'), item('garage')),
  strip(item('stationary'), item('signal'), item('speed'), item('pole')),
  strip(item('road'), item('accessory'), item('car')),
  strip({ ...item('station'), label: 'stationBuildingTab' },
    { id: 'platform', tool: 'station', label: 'platformTab', icon: 'platform', entry: { tool: 'station', tab: 'platform' } },
    { id: 'passage', tool: 'station', label: 'passageTab', icon: 'passage', entry: { tool: 'station', tab: 'passage' } }),
  strip({ ...item('land'), label: 'groundCoverTask' },
    { id: 'fence', tool: 'land', label: 'fence', icon: 'fence', entry: { tool: 'land', action: 'fence' } },
    { id: 'landTrade', tool: 'land', label: 'landTradeTask', icon: 'landTrade', entry: { tool: 'land', action: 'buy' } }),
  strip(item('city')),
  strip(item('terrain')), strip(item('remove')),
];
/** The group's item showing now: the open task, on its open page (a station tab or land action). */
export function activeStripItem(button: StripButton, tool: Tool, page?: string): StripItem | undefined {
  const items = button.items.filter(i => i.tool === tool);
  const land = page === 'sell' ? 'buy' : page;
  return items.find(i => i.entry && ('tab' in i.entry ? i.entry.tab : 'action' in i.entry ? i.entry.action : undefined) === land) ?? items[0];
}

// Tasks that exist only in a world carrying the railway/city layers.
const railwayTools: readonly Tool[] = ['land','city','station','road','car','accessory','slope','bridge','girder','tunnel','garage','signal','pole','stationary','speed'];
// One availability rule for the tool strip, the letter shortcuts and the Game menu.
export function toolAvailability(id: Tool, world: { railway: boolean; terrain: boolean; reference: boolean; roadAccessories: boolean }, blocked: boolean): 'hidden' | 'disabled' | 'enabled' {
  if (railwayTools.includes(id) && !world.railway || id === 'accessory' && !world.roadAccessories) return 'hidden';
  if (id === 'terrain' && !world.terrain || id === 'remove' && world.reference && !world.railway || id !== 'inspect' && blocked) return 'disabled';
  return 'enabled';
}

// A catalog card may open its task in a source mode (ExAV opens a distinct dialog or
// dialog page for these choices); menu items open the task as it is (P9-03-A14).
export type ToolEntry =
  | { tool: 'station'; tab: 'building' | 'platform' | 'passage' }
  | { tool: 'land'; action: 'buy' | 'cover' | 'fence' }
  | { tool: 'terrain'; scope: 'paint' | 'rectangle' | 'terrace' };
export type FleetTab = 'purchase' | 'owned' | 'controllers';
export type SharesTab = 'market' | 'holdings' | 'news';
export type MenuTarget =
  | { kind: 'tool'; tool: Tool; entry?: ToolEntry }
  | { kind: 'panel'; panel: Panel; tab?: FleetTab | SharesTab }
  | { kind: 'leave' } | { kind: 'download-map' }
  // P9-13: the installed content list and About, each a dialog.
  | { kind: 'plugins' } | { kind: 'about' }
  // The world's name, author and description, a dialog.
  | { kind: 'world-info' };
export type MenuShortcut = 'Control+Q' | 'Control+M';
export interface MenuItem {
  // Source menu items (designer field, contribution file or docking id), or port:<id>
  // for a port destination with no ExAV menu item. Bound in doc/parity/workflow-delivery.json.
  sources: readonly string[];
  labelKey: keyof typeof messages.en;
  target: MenuTarget;
  shortcut?: MenuShortcut;
  separator?: boolean;
}
export type MenuGroupId = 'file' | 'view' | 'rail' | 'road' | 'construction' | 'settings' | 'help';
const tool = (source: string | readonly string[], labelKey: keyof typeof messages.en, id: Tool, entry?: ToolEntry, separator?: boolean): MenuItem =>
  ({ sources: typeof source === 'string' ? [source] : source, labelKey, target: { kind: 'tool', tool: id, ...(entry ? { entry } : {}) }, ...(separator ? { separator } : {}) });
const panel = (source: string | readonly string[], labelKey: keyof typeof messages.en, id: Panel, extra: Partial<MenuItem> & { tab?: FleetTab | SharesTab } = {}): MenuItem => {
  const { tab, ...rest } = extra;
  return { sources: typeof source === 'string' ? [source] : source, labelKey, target: { kind: 'panel', panel: id, ...(tab ? { tab } : {}) }, ...rest };
};
// P9-03-A14 (owner direction 9 December): an item carries several source items when they
// open the same task or panel, which already offers their modes; the first source is the
// item's place in source order.
// ExAV's menu bar (MainWindow merge orders 0–6) with its plugin contributions merged.
// Where the source plugin order is unspecified (P9-F011), the port fixes one
// admissible order: Rail keeps 速度制限 before the separator and the garage before
// the three rail-plugin special rails; Construction plugin groups follow the P9-02
// fixture listing. View follows the 25 December screenshots of ExAV 2.1.1.12, with
// Land value inspection moved below Stock market. Items with no browser destination (MRU) stay with P10 and are not shown; the plugin list and About are P9-13's
// (owner direction 9 December: the plugin list sits under Help, before About).
// 音楽 and the 効果音 submenu with its あり/なし pair are one item opening the Music & sound effects panel (owner
// direction 15 December 2026; before then 効果音 was an on/off switch in the menu, P9-09).
// Owner direction 8 December: the File menu shows no visible heading in the Game menu
// (its name stays as the group's accessible name), and the Game menu drops the separators
// after Open and save, Session, Sound effects and Help.
// Owner direction 9 December: Session leaves the Game menu; the header's players button opens it.
// Owner direction 9 December (P9-03-A14): items that duplicated another item or a panel
// fold into it. Map goes (one map view per page, P9-D007; Ctrl+M still focuses it);
// Train information and Train tracking open their own Train information panel; Show
// electric poles and Height cut fold into Settings → Display; Test train colors into Options.
// Owner direction 25 December (P9-03-A15): items carry ExAV's own menu labels, English after
// FreeTrain SE. Tasks, the bank and the stock market have menu-only labels (menu*), as ExAV's
// menu names the work (線路工事) and its toolbar or window names the thing.
export const menuGroups: readonly { id: MenuGroupId; labelKey: keyof typeof messages.en; hideHeading?: true; items: readonly MenuItem[] }[] = [
  { id: 'file', labelKey: 'menuFile', hideHeading: true, items: [
    panel('menuItem_File_New', 'newWorld', 'newWorld'),
    // One Saves panel serves both ExAV dialogs (open and save).
    panel(['MenuItem_File_Open', 'MenuItem_File_Save'], 'saves', 'saves'),
    // Owner request 31 December 2026: what the save says about the world.
    { sources: ['port:world-info'], labelKey: 'worldInfo', target: { kind: 'world-info' } },
    // ExAV's File → マップ全体の画像を保存 (owner direction 25 December; before then under Help).
    { sources: ['port:download-map'], labelKey: 'downloadMap', target: { kind: 'download-map' } },
    { sources: ['menuQuit'], labelKey: 'leaveGame', target: { kind: 'leave' }, shortcut: 'Control+Q' },
  ] },
  { id: 'view', labelKey: 'view', items: [
    panel('menuItem_balanceSheet', 'balanceSheet', 'balance'),
    panel('{12DB2C30-14B2-426D-B324-639BE17268C5}', 'accountSummary', 'accounts'),
    panel('{7A5AE360-0974-4e6a-A7BB-70A3906C406E}', 'subsidiaryMarket', 'market'),
    // TrainInformationWindow and MapView 列車追跡 (TrainTrackingWindow) show the same train details, move and follow.
    panel(['{533F5EF1-2E97-46aa-A231-49BB0D2A724D}', 'menuItem_trainTracking'], 'trainInformation', 'trains'),
    panel('{C7E08038-DADA-46FD-C477-AEB5A4112B1C}', 'buildings', 'catalog'),
    panel('{8254AA45-A93B-4989-C477-3D3BD31F7A8D}', 'bankbook', 'bankbook'),
    panel('port:stations', 'stationList', 'stations'),
    panel('{25FBD928-C82D-4EB3-C477-D08AC8A5504F}', 'sharesHoldings', 'shares', { tab: 'holdings' }),
    panel('plugins/jp.co.tripod.chiname.financial.bank/BankPlugIn.cs', 'menuBank', 'bank'),
    panel('plugins/jp.co.tripod.chiname.financial.stockmarket/StockMarketPlugIn.cs', 'menuSecurities', 'shares'),
    panel('core/world/development/LandValueInspectorPlugin.cs', 'menuLandValue', 'landValue'),
  ] },
  { id: 'rail', labelKey: 'menuRail', items: [
    tool('menuItem_RailRoadConstruction', 'menuTrack', 'build'),
    tool('menuItem_SlopeRailRoad', 'menuSlope', 'slope'),
    // 跨線橋 is the Stations task's footbridge page.
    tool(['menuItem_Platform', 'menuItem_stationPassageway'], 'menuStation', 'station'),
    tool('menuItem_railStationary', 'menuAccessories', 'stationary'),
    tool('plugins/org.kohsuke.freetrain.rail.signal/src/MenuContributionImpl.cs', 'signalTask', 'signal'),
    // The 速度制限 submenu's level, slope and removal items are the Speed limits task's sections.
    tool(['plugins/SpeedLimit/MenuContributionImpl.cs#0', 'plugins/SpeedLimit/MenuContributionImpl.cs#1', 'plugins/SpeedLimit/MenuContributionImpl.cs#2'], 'speedTask', 'speed'),
    panel('menuItem_TrainPlacement', 'menuTrainPlacement', 'fleet', { tab: 'owned', separator: true }),
    panel('menuItem_TrainTrading', 'menuTrainTrading', 'fleet', { tab: 'purchase' }),
    panel('{CBB96A74-1201-4A26-82ED-B7A8C71EC5AD}', 'menuDiagram', 'fleet', { tab: 'controllers' }),
    tool('plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs', 'poleTask', 'pole', undefined, true),
    tool('plugins/org.kohsuke.freetrain.rail.garage/src/TrainGarage.cs', 'garageTask', 'garage'),
    tool('core/world/rail/BridgeRail.cs', 'bridgeTask', 'bridge'),
    tool('core/world/rail/StealSupportedRailContributionImpl.cs', 'girderTask', 'girder'),
    tool('core/world/rail/TunnelRail.cs', 'tunnelTask', 'tunnel'),
  ] },
  { id: 'road', labelKey: 'menuRoad', items: [
    tool('core/framework/MainWindow.cs#road', 'roadTask', 'road'),
    // アクセサリ(&A)... opens the Road accessories task, shown while an enabled pack supplies one.
    tool('plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs', 'menuRoadAccessory', 'accessory'),
    // 自動車(&A)... opens the Cars task (STRETCH-ROAD-CARS), as DummyCars opens its ControllerForm.
    tool('plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs', 'roadCarTask', 'car'),
  ] },
  { id: 'construction', labelKey: 'menuConstruction', items: [
    // Half-voxel buildings and the soccer stadium are City buildings catalog entries (the stadium has no
    // task of its own: owner direction 29 December 2026).
    tool(['plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs', 'plugins/jp.co.tripod.chiname.lib.halfvoxel/MenuContributionImpl.cs',
      'plugins/org.kohsuke.freetrain.soccerStadium/src/ContributionImpl.cs'], 'menuBuildings', 'city'),
    // Rectangle and terraces are the Modify terrain task's scopes.
    tool(['menuItem_terrain', 'plugins/foobarbazer.Mountain2/src/Mountain2Contribution.cs',
      'plugins/org.kohsuke.freetrain.terrain.terrace/src/TerraceContributionImpl.cs'], 'terrainTool', 'terrain'),
    // Ground cover and land trading are the Land task's actions.
    tool(['menuItem_land', 'menuItem_landProperty'], 'menuLand', 'land'),
    // ExAV's Bulldoze button has no menu item; the port adds one so every toolbar task has a menu equivalent.
    tool('port:bulldoze', 'removeTool', 'remove', undefined, true),
  ] },
  { id: 'settings', labelKey: 'settings', items: [
    // Owner direction 15 December 2026: Options, Display, Music & sound effects, City growth parameters.
    // 試験列車の色設定 is the Options panel's train colors section (P9-03-A14).
    panel(['menuItem_option', 'plugins/org.kohsuke.freetrain.trains.colorTest/src/ColorConfigCommand.cs'], 'gameOptions', 'settings'),
    // Owner direction 7 December (P9-03-A10): the Display panel and ExAV's View →
    // 発展パラメータ調整 are settings, so they sit here. 架線柱を非表示 is a Display panel
    // control (P9-D007, P9-03-A14). Owner direction 14 December: the height-cut items have
    // no menu item; the map navigation's height-cut button replaces them (P9-06-A01).
    panel(['port:view', 'plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs#hide'], 'display', 'view'),
    // 音楽 (BGM) and 効果音 あり/なし: the Music & sound effects panel's choices (owner direction 15 December 2026).
    panel(['menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect'], 'soundAndMusic', 'sound'),
    panel('core/world/development/DevelopConfigurePlugin.cs', 'developmentSettings', 'development'),
  ] },
  { id: 'help', labelKey: 'help', items: [
    panel('menuItem_onlineHelp', 'playersManual', 'help'),
    // Owner direction 9 December: Plugin list moves from File to between Help and About.
    { sources: ['menuItem_listPlugins'], labelKey: 'menuInstalledPlugins', target: { kind: 'plugins' } },
    // Credits and License open from About.
    { sources: ['menuItem_About'], labelKey: 'menuAbout', target: { kind: 'about' } },
  ] },
];
// P9-03 (owner direction 7 December): the seven source menus under four launchers.
// Game holds File, Settings and Help; Railway keeps its own; Construction holds Road
// and Construction. Each source menu keeps its heading, order and items.
export type MenuBarId = 'game' | 'view' | 'rail' | 'construction';
export const menuBar: readonly { id: MenuBarId; labelKey: keyof typeof messages.en; groups: readonly MenuGroupId[] }[] = [
  { id: 'game', labelKey: 'game', groups: ['file', 'settings', 'help'] },
  { id: 'view', labelKey: 'view', groups: ['view'] },
  { id: 'rail', labelKey: 'menuRail', groups: ['rail'] },
  { id: 'construction', labelKey: 'menuConstruction', groups: ['road', 'construction'] },
];
export const menuBarOf = (group: MenuGroupId) => menuBar.find(entry => entry.groups.includes(group))!;
// Source toolbar buttons and their menu equivalents (MAN-A01). The port's tool
// strip carries the same tasks; Time and day/night stay in the command bar and
// Display panel (P9-04/P9-05), as ExAV gives them no menu item.
export const toolbarMenu = {
  build: 'menuItem_RailRoadConstruction', slope: 'menuItem_SlopeRailRoad', station: 'menuItem_Platform',
  stationary: 'menuItem_railStationary', terrain: 'menuItem_terrain', city: 'plugins/jp.co.tripod.chiname.lib.generic/MenuContributionImpl.cs',
  remove: 'port:bulldoze', road: 'core/framework/MainWindow.cs#road', car: 'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs', accessory: 'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs', bridge: 'core/world/rail/BridgeRail.cs',
  girder: 'core/world/rail/StealSupportedRailContributionImpl.cs', tunnel: 'core/world/rail/TunnelRail.cs',
  garage: 'plugins/org.kohsuke.freetrain.rail.garage/src/TrainGarage.cs', signal: 'plugins/org.kohsuke.freetrain.rail.signal/src/MenuContributionImpl.cs',
  pole: 'plugins/org.kohsuke.freetrain.rail.electricPole/src/MenuContributionImpl.cs', speed: 'plugins/SpeedLimit/MenuContributionImpl.cs#0',
  land: 'menuItem_landProperty',
  fleet: 'menuItem_TrainTrading',
} as const satisfies Partial<Record<Tool | 'fleet', string>>;
// The only ExAV shortcuts (P9-02 `shortcuts`). Ctrl, not Cmd: Cmd+Q/Cmd+M belong to macOS.
export function menuShortcut(event: KeyboardEvent): MenuShortcut | undefined {
  if (!event.ctrlKey || event.metaKey || event.altKey || event.shiftKey || event.isComposing || event.keyCode === 229) return;
  return event.code === 'KeyQ' ? 'Control+Q' : event.code === 'KeyM' ? 'Control+M' : undefined;
}
export function menuItem(source: string) {
  for (const group of menuGroups) for (const item of group.items) if (item.sources.includes(source)) return item;
}
