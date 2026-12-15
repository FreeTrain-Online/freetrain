import {snapshotRead} from '../../src/lib/live-mixed-state.ts';
import { menuBarOf, menuGroups, panels, toolStrip, toolbarMenu, type MenuGroupId, type Tool } from '../../src/lib/game-ui.ts';
import type {City, LiveCity, LiveMixed, Mixed} from '../../src/generated/contracts.ts';
import { compatibilityURL } from './transport-helpers.ts';
import { mkdir } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { expect, type Locator, type Page, type WebSocketRoute } from '@playwright/test';
import { existsSync, readFileSync } from 'node:fs';
import { panMapBy, projectMapPoint, renderedCamera } from './map-picking.ts';
const sprites = JSON.parse(readFileSync('src/generated/sprites.json', 'utf8')).sprites as Record<string, { height: number; offset: number; mask: string[] }>;
export const bootstrap = async (page: Page) => (await (await page.request.get(compatibilityURL('/api/bootstrap', ['prototype-content-1']))).json()).snapshot;
export async function canonicalState(page:Page) {
  const response=await(await page.request.get(compatibilityURL('/api/bootstrap', ['reference-spatial-content-2', 'terrain-content-1', 'mixed-railway-content-1']))).json();
  if(response.snapshot)return snapshotRead(response.snapshot);
  // Large worlds bootstrap with metadata. Creation tests need the current
  // revision for their first replacement; Owners can read it from the save.
  if(response.role==='owner') {
    const saved=await(await page.request.get('/api/saves/download')).json();
    return {...response,revision:saved.revision};
  }
  return response;
}
/** Project independent Save 12 fixtures for comparisons with the live stream. */
export function liveCity({heat: _heat, ...city}: City): LiveCity { return city; }
export function liveMixed({accounts, city, ...mixed}: Mixed): LiveMixed {
  return {...mixed, journalCursor:String(accounts.transactions.length), bankruptcyIncrement:accounts.bankruptcyIncrement,
    rescues:liveRescues(accounts) as LiveMixed['rescues'], ...(city ? {city: liveCity(city)} : {})};
}
/** P8-08: the newest 16 retained rescues, each with its own increment (MixedWire.Rescues). */
export function liveRescues(accounts: Mixed['accounts']) {
  let cash=BigInt(accounts.baseline?.last.cashAfter ?? accounts.initialCash);
  const all=accounts.transactions.flatMap(t=>{
    const remainder=cash-BigInt(t.expenditure)+BigInt(t.revenue ?? '0');cash=BigInt(t.cashAfter);
    return t.topUps==='0'?[]:[{sequence:t.sequence,absoluteMinute:t.absoluteMinute,operation:t.operation,genre:t.genre,topUps:t.topUps,
      increment:String((cash-remainder)/BigInt(t.topUps)),cashAfter:t.cashAfter}];
  });
  return all.slice(-16);
}
// P8-14 (ECON-D037): every mixed world opens its stock market on its first live minute;
// queue assertions about other owners read the queue without its two stock updates.
export const withoutStocks = <T extends {handlerId: string}>(pending: T[]) =>
  pending.filter((a) => !a.handlerId.startsWith('economy/stocks/'));
// A mixed world (wire or save) as it would be without a stock market opening between
// `before` and `after`: no economy section, no stock callbacks, the two stock
// registrations removed from later orders and one geometry revision less. Mirrors the
// .NET StockQueue.WithoutOpening; returns `after` unchanged when `before` already traded.
// deno-lint-ignore no-explicit-any
export function withoutStockOpening(before: any, after: any): any {
  if (before.economy?.stocks?.companies?.length) return after;
  // deno-lint-ignore no-explicit-any
  const stocks = (after.queue?.pending ?? []).filter((a: any) => a.handlerId.startsWith('economy/stocks/'));
  if (before.economy !== undefined || !after.economy?.stocks?.companies?.length || stocks.length !== 2) {
    throw new Error('Not a stock market opening.');
  }
  // deno-lint-ignore no-explicit-any
  const first = stocks.map((a: any) => BigInt(a.order)).reduce((a: bigint, b: bigint) => a < b ? a : b);
  const shift = (v: string) => BigInt(v) > first ? String(BigInt(v) - 2n) : v;
  const { economy: _economy, queue, ...rest } = after;
  // deno-lint-ignore no-explicit-any
  const pending = withoutStocks(queue.pending).map((a: any) => ({ ...a, order: shift(a.order), registration: shift(a.registration) }));
  const result = { ...rest, geometryRevision: String(BigInt(after.geometryRevision) - 1n) };
  if (before.queue !== undefined) return { ...result, queue: { ...queue, nextOrder: String(BigInt(queue.nextOrder) - 2n), pending } };
  if (pending.length) throw new Error('A stock opening created a queue with other owners.');
  return result;
}
export async function savedMixed(page: Page): Promise<Mixed> {
  const response = await page.request.get('/api/saves/download');
  if (!response.ok()) throw new Error(`Canonical save HTTP ${response.status()}`);
  const {mixed} = await response.json();
  if (!mixed) throw new Error('Expected a mixed Save 12 checkpoint');
  return mixed;
}
export async function bootstrapSnapshot(page: Page, path: string) {
  const response = await page.request.get(path);
  if (!response.ok()) throw new Error(`Bootstrap HTTP ${response.status()}`);
  const {snapshot} = await response.json();
  return snapshot && snapshotRead(snapshot);
}
// Client lifecycle fixture only: no save loading or server world replacement is implied.
export async function worldReplacementFixture(page:Page) {
  let client:WebSocketRoute|undefined,replaced=false;
  await page.routeWebSocket('**/api/session?*',route=>{
    const server=route.connectToServer();client=route;
    server.onMessage(message=>{
      const data=JSON.parse(String(message));
      if(!replaced||!['snapshot','delta','soundEvent'].includes(data.type))route.send(message);
    });
  });
  return async()=>{
    const next=await bootstrap(page);next.worldEpoch=String(BigInt(next.worldEpoch)+1n);
    next.trains.forEach((train:any)=>{train.controlLease=null;});replaced=true;
    if(!client)throw new Error('Fixture connection missing');
    client.send(JSON.stringify(next));return next;
  };
}
export async function ready(page: Page, language = 'en') {
  await expect(page.locator('.command-bar')).toBeVisible();
  await expect(page.getByTestId('connection')).toHaveText(language === 'ja' ? 'ゲームに接続済み' : 'Connected to game');
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'live');
}
export async function closePanel(page: Page) {
  const close = page.locator('.primary-panel .panel-title button:last-child');
  if (await close.count()) await close.click();
  // Help → Player's manual opens a modal manual dialog instead of a panel (b9f7a119).
  const manual = page.locator('.decision-dialog:has(iframe)');
  if (await manual.count()) { await manual.locator('.panel-footer button.primary').click(); await expect(manual).toHaveCount(0); }
}
// The height cut is set only from the map navigation button's slider (owner direction 14 December).
export async function setHeightCut(page: Page, level: number) {
  const toggle = page.getByTestId('height-cut-toggle');
  if (await toggle.getAttribute('aria-expanded') !== 'true') await toggle.click();
  const slider = page.locator('#height-cut-popup input[type="range"]');
  await slider.fill(String(level));
  await slider.press('Escape');
  await expect(page.locator('#height-cut-popup')).toHaveCount(0);
}
// P9-10: a task's selector is a shared catalog card. Open the catalog from the
// task, choose the card (and optionally its inline direction), then close it so
// the map stays clear for targeting.
export async function chooseCatalog(page: Page, id: string, options: { direction?: 0 | 2 | 4 | 6; keepOpen?: boolean; tap?: boolean; art?: boolean; count?: number } = {}) {
  const catalog = page.locator('#building-catalog');
  // A catalog left open on another category (e.g. station buildings on the Platforms page)
  // switches to the task's own category through the task's launcher.
  if (!await catalog.isVisible() || !await catalog.locator(`[data-catalog-variant="${id}"]`).count()) {
    const launch = page.locator('.map-stage .tool-card').getByRole('button', { name: /^(Choose from catalog|一覧から選択)$/ }).first();
    if (options.tap) await launch.tap(); else await launch.click();
    await expect(catalog).toBeVisible();
  }
  const card = catalog.locator(`[data-catalog-variant="${id}"]`);
  if (!await card.isVisible()) {
    const search = catalog.locator('input[type="search"]');
    if (await search.inputValue()) await search.fill('');
  }
  // Every choice of the family, each with its exact identity.
  if (options.count !== undefined) await expect(catalog.locator('[data-catalog-variant]')).toHaveCount(options.count);
  if (options.tap) await card.tap(); else await card.click();
  const item = catalog.locator(`li[data-variant="${id}"]`);
  await expect(item).toHaveClass(/catalog-active/);
  if (options.direction !== undefined) {
    const direction = item.locator('.catalog-options').last().getByRole('button').nth(options.direction / 2);
    if (options.tap) await direction.tap(); else await direction.click();
    await expect(direction).toHaveAttribute('aria-pressed', 'true');
  }
  if (options.art) await expect(item.locator('.catalog-preview img')).toBeVisible();
  if (!options.keepOpen) { await catalog.getByRole('button', { name: /^(Close building catalog|建物一覧を閉じる)$/ }).click(); await expect(catalog).toBeHidden(); }
}
// P9-11: the catalog's category tree (CategoryTreeWnd). Shows the tree, expands the
// node's ancestors and selects it: a category id, or catalogNodeId() of a source group.
// Node ids follow building-catalog.ts catalogNodeId (pinned by category-tree.test.ts);
// that module's JSON imports do not load in the Playwright runner.
export const catalogNode = (category: string, group?: string, subgroup?: string) =>
  group === undefined ? category : JSON.stringify(subgroup === undefined ? [category, group] : [category, group, subgroup]);
export async function chooseCatalogNode(catalog: Locator, node: string, tap = false) {
  const press = (target: Locator) => tap ? target.tap() : target.click();
  const toggle = catalog.locator('.catalog-tree-toggle');
  if (await toggle.getAttribute('aria-expanded') !== 'true') await press(toggle);
  const parts: string[] = node.startsWith('[') ? JSON.parse(node) : [node];
  const item = (id: string) => catalog.locator(`[role="treeitem"][data-catalog-node='${id}']`);
  const expand = async (id: string) => {
    if (await item(id).getAttribute('aria-expanded') === 'false') await press(item(id).locator(':scope > .catalog-tree-row .catalog-tree-twisty'));
  };
  // The category's menu group is the collapsed top-level node that holds it.
  const menus = await catalog.locator('.catalog-tree > [role="treeitem"][aria-expanded="false"]').evaluateAll(n => n.map(e => e.getAttribute('data-catalog-node')!));
  for (const menu of menus) { if (await item(parts[0]).count()) break; await expand(menu); }
  for (const ancestor of [parts[0], ...(parts.length > 2 ? [JSON.stringify(parts.slice(0, 2))] : [])].filter(id => id !== node)) await expand(ancestor);
  await press(item(node).locator(':scope > .catalog-tree-row .catalog-tree-label'));
  // On a phone, choosing a leaf closes the tree; the toggle names the selected node.
  await expectCatalogNode(catalog, node);
}
export const expectCatalogNode = (catalog: Locator, node: string) => expect(catalog.locator('.catalog-tree-toggle')).toHaveAttribute('data-catalog-selected', node);
// P9-10: TrainTradingDialog's length is the browsed train's retained choice.
export async function chooseTrainLength(page: Page, cars: number) {
  const length = page.getByLabel(/^(Formation length \(cars\)|編成両数（両）)$/);
  await length.selectOption(String(cars)); await expect(length).toHaveValue(String(cars));
}
// Touch coordinates must reach the canvas even when localized task text changes
// the narrow sheet's height. Pan using ordinary map input before the real tap.
export async function exposeMapPoint(page:Page,point:{x:number;y:number}) {
  const canvas=page.locator('canvas.world-canvas');
  const target=await canvas.evaluate((el,p)=>{
    if(document.elementFromPoint(p.x,p.y)===el)return p;
    const r=el.getBoundingClientRect();
    for(const y of [.3,.2,.4,.5,.6])for(const x of [.5,.4,.6,.3,.7]){
      const q={x:r.x+r.width*x,y:r.y+r.height*y};
      if(document.elementFromPoint(q.x,q.y)===el)return q;
    }
    throw new Error('Map has no clear point for touch input');
  },point);
  if(target.x===point.x&&target.y===point.y)return point;
  const before=await renderedCamera(page);
  const world=await canvas.evaluate((el,{point,camera})=>{const r=el.getBoundingClientRect();return {x:camera.x+(point.x-r.x-r.width/2)/camera.zoom,y:camera.y+(point.y-r.y-r.height/2)/camera.zoom};},{point,camera:before});
  const camera=await panMapBy(page,{x:point.x-target.x,y:point.y-target.y});
  const {point:result}=await projectMapPoint(page,world,camera);
  expect(await canvas.evaluate((el,p)=>document.elementFromPoint(p.x,p.y)===el,result)).toBe(true);
  return result;
}
export async function previewRemovalLine(page:Page,from:number[],to:number[],level=1,ja=false){
 const tool=page.getByRole('button',{name:ja?'撤去':'Remove',exact:true});
 if(await tool.getAttribute('aria-pressed')!=='true')await tool.click();
 await page.getByLabel(ja?'撤去範囲':'Removal selection',{exact:true}).selectOption('line');
 for(const [label,value] of [[ja?'始点 X':'Start X',from[0]],[ja?'始点 Y':'Start Y',from[1]],[ja?'終点 X':'End X',to[0]],[ja?'終点 Y':'End Y',to[1]],[ja?'撤去する高さ':'Removal level',level]] as const)
  await page.getByLabel(label,{exact:true}).fill(String(value));
 await page.getByRole('button',{name:ja?'撤去をプレビュー':'Preview removal',exact:true}).click();
 await expect(page.getByRole('button',{name:ja?'撤去を確定':'Confirm removal',exact:true})).toBeEnabled();
}
export async function confirmRemoval(page:Page,ja=false){
 await page.getByRole('button',{name:ja?'撤去を確定':'Confirm removal',exact:true}).click();
 await expect(page.locator('.command-feedback')).toHaveAttribute('data-feedback','accepted');
 await expect(page.getByRole('button',{name:ja?'撤去を確定':'Confirm removal',exact:true})).toBeDisabled();
}
export async function openPanel(page: Page, id: string, language = 'en') {
  const labels: Record<string, string[]> = { stations: ['Station list', '駅一覧'], trains: ['Train information', '列車の情報'], landValue: ['Land value inspection', '地価の検査'], fleet: ['Trains', '列車'], newWorld: ['New world', '新しい世界'], inspector: ['Selected object', '選択した対象'], catalog: ['Building catalog', '建物一覧'], saves: ['Save and restore', '保存と復元'], view: ['Display', '表示'], settings: ['Game options', 'ゲームオプション'], sound: ['Music & sound', '音楽・効果音'], development: ['City growth parameters', '発展パラメータ調整'], accounts: ['Sales report', '売上レポート'], balance: ['Balance sheet', 'バランスシート'], market: ['Subsidiary trading', '子会社売買'], bank: ['Bank counter', '銀行窓口'], bankbook: ['Loans and deposits', '借入金・預金一覧'], shares: ['Stock market', '株式市場'], holdings: ['Stock holdings', '保有株式一覧'], session: ['Session', '接続情報'], help: ["Player's manual", 'プレイヤーマニュアル'] };
  await closePanel(page);
  // P9-03-A12: Train trading opens Trains on its purchase page.
  if (id === 'fleet') {
    await page.locator('.tool-strip button[data-fleet-tab="purchase"]').click();
    await expect(page.locator('.primary-panel h2')).toHaveText(labels[id][language === 'ja' ? 1 : 0]);
    return;
  }
  // Session has no menu item: the command bar's players button opens it, or the
  // Menu list's Session entry where narrow layouts hide that button.
  if (id === 'session') {
    const presence = page.locator('.command-bar .session-presence');
    if (await presence.isVisible()) await presence.click();
    else { await page.locator('.command-bar .game-launcher').click(); await page.locator('#game-menu .overflow-session').click(); }
    await expect(page.locator('.primary-panel h2')).toHaveText(labels[id][language === 'ja' ? 1 : 0]);
    return;
  }
  await openMenu(page, panelMenu(id));
  await page.locator('#game-menu').getByRole('button', { name: labels[id][language === 'ja' ? 1 : 0], exact: true }).click();
}
// P9-03-A11: the strip button holding a task. Special rails holds four tasks and
// Buildings the stadium; signals, poles and speed limits have none (count 0).
export const stripButton = (page: Page, tool: Tool) => page.locator(`.tool-strip button[data-tools~="${tool}"]`);
const ownButton = (tool: Tool) => toolStrip.some(b => b.id !== 'specialRail' && b.members[0] === tool);
// The menu item opening a task (the source's toolbar/menu equivalence, MAN-A01).
async function taskMenuItem(page: Page, tool: Tool, tap = false) {
  const source = (toolbarMenu as Record<string, string>)[tool];
  const group = menuGroups.find(g => g.items.some(i => i.sources.includes(source)));
  if (!group) throw new Error(`No menu item opens ${tool}`);
  await openMenu(page, group.id, tap);
  const item = page.locator(`#game-menu button[data-menu-source~="${source}"]`);
  await item.scrollIntoViewIfNeeded();
  return item;
}
// Tasks with no menu item or strip button of their own, opened by their catalog card:
// the soccer stadium's menu source is a City buildings item (01aadc28), and its card
// sits in the catalog's special-structure category.
const catalogOnly: Partial<Record<Tool, { node: string; id: string }>> = {
  stadium: { node: 'structure', id: '{458C17B4-9426-4060-97B5-9A7090664175}' },
};
// Opens exactly this task: its own strip button (unless already pressed), its catalog
// card, otherwise its menu item, which never toggles a task off (P9-03-A05).
export async function openTask(page: Page, tool: Tool, tap = false) {
  const card = catalogOnly[tool];
  if (card) {
    const canvas = page.locator('canvas.world-canvas');
    if (await canvas.getAttribute('data-tool') === tool) return;
    const buildings = stripButton(page, tool), catalog = page.locator('#building-catalog');
    // Buildings opens City buildings with its catalog; if City buildings is already
    // open with the catalog closed, toggle it off and on to reopen the catalog.
    if (await buildings.getAttribute('aria-pressed') === 'true' && !await catalog.isVisible()) {
      await (tap ? buildings.tap() : buildings.click());
      await expect(buildings).toHaveAttribute('aria-pressed', 'false');
    }
    if (await buildings.getAttribute('aria-pressed') !== 'true') await (tap ? buildings.tap() : buildings.click());
    await expect(catalog).toBeVisible();
    await chooseCatalogNode(catalog, card.node, tap);
    const choice = catalog.locator(`[data-catalog-variant="${card.id}"]`);
    await (tap ? choice.tap() : choice.click());
    await expect(canvas).toHaveAttribute('data-tool', tool);
    await expect(buildings).toHaveAttribute('aria-pressed', 'true');
    // Leave the task card as its menu item did: without the catalog over it.
    const close = catalog.locator('.panel-actions > button:not(.sheet-toggle)');
    await (tap ? close.tap() : close.click());
    await expect(catalog).toHaveCount(0);
    return;
  }
  if (ownButton(tool)) {
    const button = stripButton(page, tool);
    if (await button.getAttribute('aria-pressed') !== 'true') await (tap ? button.tap() : button.click());
    await expect(button).toHaveAttribute('aria-pressed', 'true');
    return;
  }
  const item = await taskMenuItem(page, tool, tap);
  await (tap ? item.tap() : item.click());
  await expect(page.locator('#game-menu')).toHaveCount(0);
  if (await stripButton(page, tool).count()) await expect(stripButton(page, tool)).toHaveAttribute('aria-pressed', 'true');
}
// The open task is exactly this one (the map's data-tool), with its strip button
// pressed when it has one.
export async function expectTask(page: Page, tool: Tool) {
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-tool', tool);
  if (await stripButton(page, tool).count()) await expect(stripButton(page, tool)).toHaveAttribute('aria-pressed', 'true');
}
// A task is present and enabled or disabled (Observer, pending work): its strip
// button, or for a task without one its menu item (same availability rule).
export async function expectTaskAvailable(page: Page, tool: Tool, enabled: boolean) {
  const button = stripButton(page, tool);
  if (await button.count()) { await (enabled ? expect(button).toBeEnabled() : expect(button).toBeDisabled()); return; }
  const item = await taskMenuItem(page, tool);
  await (enabled ? expect(item).toBeEnabled() : expect(item).toBeDisabled());
  await closeMenus(page);
}
export const expectTaskDisabled = (page: Page, tool: Tool) => expectTaskAvailable(page, tool, false);
// Escape closes one menu level (a narrow submenu returns to the Game list first).
export async function closeMenus(page: Page) {
  for (let i = 0; i < 2 && await page.locator('#game-menu').isVisible(); i++) await page.keyboard.press('Escape');
  await expect(page.locator('#game-menu')).toHaveCount(0);
}
// P9-03: the ExAV menu holding a panel's own launcher item.
export function panelMenu(id: string): MenuGroupId {
  const group = menuGroups.find(g => g.items.some(i => i.target.kind === 'panel' && i.target.panel === id && i.labelKey === panels[id as keyof typeof panels]));
  if (!group) throw new Error(`No menu launches panel ${id}`);
  return group.id;
}
// Opens the launcher holding one of ExAV's seven source menus: a command-bar launcher
// on wide layouts, or Game ▾ and then that launcher's entry on narrow ones. Clicks,
// or taps on touch pages.
// Serves the built stand-alone manual (manual/dist) for the in-game Manual dialog's iframe.
export async function localManual(page: Page) {
  const root = resolve('manual/dist');
  await page.route('https://freetrain-online.github.io/freetrain/**', async route => {
    const path = new URL(route.request().url()).pathname.replace(/^\/freetrain\//, '');
    const file = resolve(root, path || 'index.html');
    if (!file.startsWith(`${root}/`) || !existsSync(file)) throw new Error(`Manual asset missing: ${path}`);
    await route.fulfill({ path: file });
  });
}
export async function openMenu(page: Page, group: MenuGroupId, tap = false) {
  const press = (l: import('@playwright/test').Locator) => tap ? l.tap() : l.click();
  const menu = page.locator('#game-menu');
  if (await menu.locator(`[data-menu-group="${group}"]`).isVisible()) return;
  const bar = menuBarOf(group).id;
  const launcher = page.locator(`.menu-bar [data-menu-launcher="${bar}"]`);
  if (await launcher.isVisible()) await press(launcher);
  else {
    if (!await menu.isVisible()) await press(page.locator('.command-bar .game-launcher'));
    else if (await menu.locator('.menu-back').isVisible()) await press(menu.locator('.menu-back'));
    await press(menu.locator(`[data-menu-open="${bar}"]`));
  }
  await expect(menu.locator(`[data-menu-group="${group}"]`)).toBeVisible();
}
// P9-09: the Sound effects switch, a check box in Game → Settings → Music & sound (owner direction
// 15 December 2026), reached by its source menu item in either language. Clicking it is a real gesture,
// so switching on also starts audio output. Any open panel is closed, and so is Music & sound.
export async function openSoundPanel(page: Page) {
  await closePanel(page);
  await openMenu(page, 'settings');
  await page.locator('#game-menu button[data-menu-source~="menuItem_soundEffect"]').click();
  await expect(page.getByTestId('sound-effect-controls')).toBeVisible();
}
export async function setSoundEffects(page: Page, on: boolean) {
  await openSoundPanel(page);
  const box = page.getByTestId('sound-effects');
  if (await box.isChecked() !== on) await box.click();
  await expect(box).toBeChecked({ checked: on });
  await closePanel(page);
}
// P9-04: the Time drop-down (ExAV tbTimer). A speed item sets the shared rate and, as
// the source's timer.Start(), resumes a paused clock; 一時停止 pauses.
const clockSources: Record<number, string> = { 0.125: 'port:viewing-slowest', 0.25: 'port:viewing-slower', 0.5: 'menuItem_ClockGo1', 1: 'menuItem_ClockGo2', 2: 'menuItem_ClockGo3', 8: 'menuItem_ClockGo4' };
export async function chooseClock(page: Page, source: string, tap = false) {
  const launcher = page.locator('.command-bar .game-speed');
  if (!await page.locator('#game-menu.clock-menu').isVisible()) await (tap ? launcher.tap() : launcher.click());
  const item = page.locator(`#game-menu [data-clock-source="${source}"]`);
  await (tap ? item.tap() : item.click());
  await expect(page.locator('#game-menu')).toBeHidden();
}
export async function setGameSpeed(page: Page, rate: number, tap = false) {
  await chooseClock(page, clockSources[rate], tap);
  await expect(page.locator('.command-bar .game-speed')).toHaveAttribute('data-rate', String(rate));
  await expect(page.locator('.command-bar .clock-toggle')).toHaveText(/Ⅱ/);
}
export async function at(page: Page, p: { x: number; y: number; z: number }, offset = { x: 0, y: 0 }) {
  return page.locator('canvas').evaluate((el, args) => {
    const canvas = el as HTMLCanvasElement, [cx, cy] = canvas.dataset.camera!.split(',').map(Number), zoom = Number(canvas.dataset.zoom), r = canvas.getBoundingClientRect();
    return { x: r.x + r.width / 2 + (16 * (args.p.x + args.p.y) - cx + args.offset.x) * zoom, y: r.y + r.height / 2 + (8 * (args.p.y - args.p.x) - 16 * args.p.z - cy + args.offset.y) * zoom };
  }, { p, offset });
}
export async function clickTile(page: Page, p: { x: number; y: number; z: number }) { const q = await at(page, p); await page.mouse.click(q.x, q.y); }
export async function clickSprite(page: Page, p: { x: number; y: number; z: number }, name: string) {
  const s = sprites[name]; let pixel = { x: 16, y: Math.floor(s.height / 2) };
  if (s.mask[pixel.y][pixel.x] !== '1') { const y = s.mask.findIndex(row => row.includes('1')); pixel = { x: s.mask[y].indexOf('1'), y }; }
  const q = await at(page, p, { x: pixel.x - 16 + .5, y: pixel.y - s.offset - 8 + .5 }); await page.mouse.click(q.x, q.y);
}
export async function selectTrain(page: Page) {
  await closePanel(page);
  const train = (await bootstrap(page)).trains[0];
  await clickSprite(page, train.position, `train-${({0:'north',2:'east',4:'south',6:'west'} as Record<number,string>)[train.heading]}`);
  await expect(page.getByTestId('train-position')).toBeVisible();
}
export async function selectStation(page: Page) {
  await closePanel(page);
  const station = (await bootstrap(page)).stations[0], q = await at(page, station.position, { x: 0, y: -12 });
  await page.mouse.click(q.x, q.y); await expect(page.getByTestId('confirmed-name')).toBeVisible();
}

/** Store measurements alongside the current run, grouped by behavior. */
export async function evidenceDirectory(category: string) {
  const directory = join(process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!, category);
  await mkdir(directory, { recursive: true });
  return directory;
}
