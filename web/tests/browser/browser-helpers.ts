import {snapshotRead} from '../../src/lib/live-mixed-state.ts';
import { savedHeatNumbers } from '../helpers/saved-heat.ts';
import { menuBarOf, menuGroups, toolStrip, toolbarMenu, type MenuGroupId, type Tool } from '../../src/lib/game-ui.ts';
import type {City, LiveCity, LiveMixed, Mixed} from '../../src/generated/contracts.ts';
import { compatibilityURL } from './transport-helpers.ts';
import { mkdir } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { expect, type Locator, type Page } from '@playwright/test';
import { existsSync } from 'node:fs';
import { savedProjection } from './assertions.ts';
import { panMapBy, projectMapPoint, renderedCamera } from './map-picking.ts';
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
  return savedProjection({...mixed, journalCursor:String(accounts.transactions.length), bankruptcyIncrement:accounts.bankruptcyIncrement,
    rescues:liveRescues(accounts) as LiveMixed['rescues'], ...(city ? {city: liveCity(city)} : {})});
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
  if (!mixed) throw new Error('Expected a mixed checkpoint');
  // Save 16 stores heat compactly; compare it in the snapshot's number-array form.
  if (mixed.city?.heat) mixed.city.heat = savedHeatNumbers(mixed.city.heat);
  return mixed;
}
export async function bootstrapSnapshot(page: Page, path: string) {
  const response = await page.request.get(path);
  if (!response.ok()) throw new Error(`Bootstrap HTTP ${response.status()}`);
  const {snapshot} = await response.json();
  return snapshot && snapshotRead(snapshot);
}
export async function ready(page: Page, language = 'en') {
  await expect(page.locator('.command-bar')).toBeVisible({ timeout: 15_000 });
  await expect(page.getByTestId('connection')).toHaveText(language === 'ja' ? 'ゲームに接続済み' : 'Connected to game');
  await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-scene', 'live');
}
export async function closePanel(page: Page) {
  const close = page.locator('.primary-panel .panel-title button:last-child');
  if (await close.count()) await close.click();
  // Help → Online help opens a modal manual dialog instead of a panel (b9f7a119).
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
// A catalog card holding this design. Only the selected card shows its options, so an
// unselected card's other designs have no button of their own.
export const catalogCard = (catalog: Locator, id: string) => catalog.locator(`.catalog-item[data-variants~="${id}"]`);
export const catalogVariantIds = (catalog: Locator) => catalog.locator('.catalog-item').evaluateAll(cards =>
  cards.flatMap(card => card.getAttribute('data-variants')!.split(' ')));
// On a phone, picking an object or tapping the map with a placement tool leaves only the review and its buttons
// (compact-placement.spec.ts). Cancel drops the target, then brings the catalog and the task's options back.
export async function showPanels(page: Page) {
  const compact = page.locator('.map-stage.compact-placement');
  await expect(async () => {
    if (await compact.count()) await compact.locator('.task-confirm .form-actions button:not(.primary)').click({ timeout: 1000 });
    await expect(compact).toHaveCount(0, { timeout: 250 });
  }).toPass({ timeout: 10_000 });
}
// On a phone the open catalog covers the map and the task card. These move between the two; elsewhere both are
// already shown and nothing is pressed.
export async function showCatalog(page: Page) {
  await expect(async () => {
    if (await page.locator('.map-stage.catalog-minimized').count()) await page.locator('.catalog-strip-open').click({ timeout: 1000 });
    await expect(page.locator('#building-catalog')).toBeVisible({ timeout: 250 });
  }).toPass({ timeout: 10_000 });
}
export async function showTaskOptions(page: Page) {
  const folded = page.locator('.map-stage.compact-placement');
  await expect(async () => {
    if (await page.locator('.map-stage.phone-catalog:not(.catalog-minimized)').count()) await page.locator('.catalog-reduce').click({ timeout: 1000 });
    if (await folded.and(page.locator('.catalog-minimized')).count()) await page.locator('.catalog-strip-main > button').last().click({ timeout: 1000 });
    await expect(folded).toHaveCount(0, { timeout: 250 });
    await expect(page.locator('.map-stage .tool-card').first()).toBeVisible({ timeout: 250 });
  }).toPass({ timeout: 10_000 });
}
// Selects a design as a player does: its card, then its button when the card holds several.
export async function chooseCatalogVariant(catalog: Locator, id: string, press = (target: Locator) => target.click()) {
  const card = catalogCard(catalog, id), option = card.locator(`.catalog-options [data-catalog-variant="${id}"]`);
  await showCatalog(catalog.page());
  if (!await option.count()) {
    await press(card.locator('.catalog-item-main'));
    await expect(card).toHaveClass(/catalog-active/);
    await showPanels(catalog.page());
  }
  if (await card.getAttribute('data-variant') !== id || await option.count()) await press(option);
  await expect(card).toHaveAttribute('data-variant', id);
}
// P9-10: a task's selector is a shared catalog card. Open the catalog from the
// task, choose the card (and optionally its inline direction), then close it so
// the map stays clear for targeting.
export async function chooseCatalog(page: Page, id: string, options: { direction?: 0 | 2 | 4 | 6; keepOpen?: boolean; tap?: boolean; art?: boolean; count?: number } = {}) {
  await showPanels(page);
  const catalog = page.locator('#building-catalog');
  // A catalog left open on another category (e.g. station buildings on the Platforms page)
  // switches to the task's own category through the task's launcher.
  if (!await catalog.isVisible() || !await catalogCard(catalog, id).count()) {
    const launch = page.locator('.map-stage .tool-card').getByRole('button', { name: /^(Choose from catalog|一覧から選択)$/ }).first();
    if (options.tap) await launch.tap(); else await launch.click();
    await expect(catalog).toBeVisible();
  }
  const card = catalogCard(catalog, id);
  if (!await card.isVisible()) {
    const search = catalog.locator('input[type="search"]');
    if (await search.inputValue()) await search.fill('');
  }
  // Every choice of the family, each with its exact identity.
  if (options.count !== undefined) await expect.poll(async () => (await catalogVariantIds(catalog)).length).toBe(options.count);
  await chooseCatalogVariant(catalog, id, target => options.tap ? target.tap() : target.click());
  const item = catalog.locator(`li[data-variant="${id}"]`);
  await expect(item).toHaveClass(/catalog-active/);
  if (options.direction !== undefined) {
    const direction = item.locator('.catalog-options').last().getByRole('button').nth(options.direction / 2);
    if (options.tap) await direction.tap(); else await direction.click();
    await expect(direction).toHaveAttribute('aria-pressed', 'true');
  }
  if (options.art) {
    const preview = item.locator('.catalog-preview');
    await preview.scrollIntoViewIfNeeded();
    await expect(preview.locator('img')).toBeVisible();
  }
  if (!options.keepOpen) { await catalog.getByRole('button', { name: /^(Close building catalog|建物類別一覧を閉じる)$/ }).click(); await expect(catalog).toBeHidden(); }
}
// The catalog adds cards in pages as the list's end nears. Scroll until every card is shown.
export async function showAllCatalogCards(catalog: Locator) {
  const more = catalog.locator('.catalog-more');
  await expect.poll(async () => {
    if (await more.count()) await more.scrollIntoViewIfNeeded({ timeout: 1000 }).catch(() => {});
    return more.count();
  }).toBe(0);
}
// Platform styles and passage materials are menus in their own task cards, not catalog cards.
const eitherLabel = (page: Page, ja: string, en: string) => page.getByRole('combobox', { name: new RegExp(`^(${ja}|${en})$`) });
export async function choosePlatform(page: Page, style: string, direction?: 0 | 2 | 4 | 6) {
  await eitherLabel(page, '狭いホームの種類', 'Slim platform style').selectOption(style);
  if (direction !== undefined) await chooseDirection(page, /^(ホームの向き|Platform direction)$/, direction);
}
// A slope, platform, signal or sloped speed limit takes its direction from four pictures.
export async function chooseDirection(page: Page, label: string | RegExp, direction: number) {
  const picture = page.locator('.tool-card').getByRole('group', { name: label, exact: true }).locator(`button[data-direction="${direction}"]`);
  await picture.click();
  await expect(picture).toHaveAttribute('aria-pressed', 'true');
}
export const choosePassageMaterial = (page: Page, material: string) =>
  eitherLabel(page, '(?:通路|階段)の素材', '(?:Passage|Stair) material').selectOption(material);
// Shows the tree, expands the node's ancestors and selects it. ExAV taxonomy
// nodes use tax:<id>; tool-family shortcuts use their category id.
// The module's JSON imports do not load in the Playwright runner.
export const catalogNode = (category: string, group?: string, subgroup?: string) =>
  group === undefined ? category : group.startsWith('tax:') ? group : JSON.stringify(subgroup === undefined ? [category, group] : [category, group, subgroup]);
export async function chooseCatalogNode(catalog: Locator, node: string, tap = false) {
  const press = (target: Locator) => tap ? target.tap() : target.click();
  const toggle = catalog.locator('.catalog-tree-toggle');
  if (await toggle.getAttribute('aria-expanded') !== 'true') await press(toggle);
  const item = (id: string) => catalog.locator(`[role="treeitem"][data-catalog-node='${id}']`);
  const expand = async (id: string) => {
    if (await item(id).getAttribute('aria-expanded') === 'false') await press(item(id).locator(':scope > .catalog-tree-row .catalog-tree-twisty'));
  };
  // Reveal the target through the populated category branches.
  for (let depth = 0; depth < 8 && !await item(node).count(); depth++) {
    const collapsed = await catalog.locator('.catalog-tree [role="treeitem"][aria-expanded="false"]').evaluateAll(n => n.map(e => e.getAttribute('data-catalog-node')!));
    if (!collapsed.length) break;
    for (const id of collapsed) await expand(id);
  }
  await press(item(node).locator(':scope > .catalog-tree-row .catalog-tree-label'));
  // On a phone, choosing a leaf closes the tree; the toggle names the selected node.
  await expectCatalogNode(catalog, node);
}
export const expectCatalogNode = (catalog: Locator, node: string) => expect(catalog.locator('.catalog-tree-toggle')).toHaveAttribute('data-catalog-selected', node);
// P9-10: TrainTradingDialog's length is the browsed train's retained choice.
/** The Owned trains page's developer coordinates (src/lib/dev-mode.ts), which act as a click on the map: places the selected train with its
 * tail there or, where it already stands, reverses it. */
export async function actOnTrainAt(page: Page, [x, y, z]: readonly [number, number, number]) {
  const controls = page.locator('.deployment-controls');
  for (const [axis, value] of [['X', x], ['Y', y], ['Z', z]] as const) await controls.getByLabel(axis, { exact: true }).fill(String(value));
  await controls.getByLabel('Z', { exact: true }).press('Enter');
}
/** Withdraws the train selected on the Owned trains page. */
export async function withdrawTrain(page: Page, text: Record<string, string>, id: string) {
  await page.locator('.fleet-details').getByRole('button', { name: text.deploymentWithdraw, exact: true }).click();
  await expect.poll(async () => (await canonicalState(page)).mixed.fleet.trains.find((t: any) => t.id === id).state).toBe('unplaced');
}
/** Sells the selected unplaced train and answers the confirmation. */
export async function sellTrain(page: Page, text: Record<string, string>) {
  await page.locator('.fleet-details').getByRole('button', { name: text.stockSell, exact: true }).click();
  await page.getByRole('dialog', { name: text.stockSellTitle, exact: true }).getByRole('button', { name: text.stockSell, exact: true }).click();
}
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
/** Select a diagram in the Diagrams page's list. */
export async function chooseController(manager: Locator, id: string) { await closeDiagramMap(manager); await manager.locator(`tr[data-controller-id="${id}"] button`).click(); }
/** Back to the list, if a diagram is being set up on the map. */
export async function closeDiagramMap(manager: Locator) {
  const map = manager.locator('.diagram-map');
  await expect(map.or(manager.locator('.diagram-list'))).toBeVisible();
  if (await map.isVisible()) await map.getByRole('button').last().click();
}
/** Settings, then the list of the selected diagram's locations. Safe to repeat while the diagram is being set up on the map. */
export async function openDiagramLocations(manager: Locator, text: Record<string, string>) {
  const settings = manager.getByRole('button', { name: text.diagramConfigure, exact: true }), locations = manager.getByRole('button', { name: text.diagramLocations, exact: true });
  await expect(settings.or(locations)).toBeVisible();
  if (await settings.isVisible()) await settings.click();
  await locations.click();
}
/** A card of the Open and save list. */
export const saveCard = (page: Page, id: string) => page.locator(`button.save-card[data-slot="${id}"]`);
/** Saves to a new slot with Open and save open; returns its ID. The new slot is selected. */
export async function saveInNewSlot(page: Page, text: Record<string, string>) {
  const response = page.waitForResponse(r => new URL(r.url()).pathname === '/api/saves/new');
  await page.getByRole('button', { name: text.saveNewSlot, exact: true }).click();
  const { id } = await (await response).json();
  await expect(saveCard(page, id)).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByTestId('save-feedback')).toHaveText('');
  return id as string;
}
/** The popup of a failed save action: checks its message and closes it. */
export async function dismissSaveError(page: Page, message: string) {
  const error = page.getByTestId('save-error');
  await expect(error).toContainText(message);
  await page.locator('dialog.decision-dialog', { has: error }).locator('.panel-footer button').click();
  await expect(error).toHaveCount(0);
}
/** A save written with other content (D4) is not refused: its question is checked and declined. */
export async function declineChangedContent(page: Page, text: Record<string, string>) {
  const dialog = page.getByRole('dialog', { name: text.changedContentTitle, exact: true });
  await dialog.getByRole('button', { name: text.cancel, exact: true }).click();
  await expect(dialog).toHaveCount(0);
}
export async function openPanel(page: Page, id: string, language = 'en') {
  const labels: Record<string, string[]> = { stations: ['Station list', '駅一覧'], trains: ['Train information', '列車情報'], landValue: ['Land value inspection', '地価の検査'], fleet: ['Trains', '列車'], newWorld: ['New world', '新規作成'], inspector: ['Selected object', '選択した対象'], catalog: ['Building catalog', '建物類別一覧'], saves: ['Open and save', '開く・保存'], view: ['Display', '表示'], settings: ['Options', 'オプション'], sound: ['Music & sound effects', '音楽・効果音'], development: ['City growth parameters', '発展パラメータ調整'], accounts: ['Sales report', '売上情報'], balance: ['Balance sheet', 'バランスシート'], market: ['Subsidiary trading', '子会社売買'], bank: ['Bank', '銀行'], bankbook: ['Loans and deposits', '借入金・預金一覧'], shares: ['Stock market', '証券会社'], holdings: ['Stock holdings', '保有株式一覧'], session: ['Session', '接続情報'], help: ['Online help', 'オンラインヘルプ'] };
  await closePanel(page);
  // P9-03-A12: Train trading, in the Trains button's toolbar, opens Trains on its purchase page.
  if (id === 'fleet') {
    await fleetButton(page).click(); await toolFlyout(page).locator('button[data-fleet-tab="purchase"]').click();
    await expect(toolFlyout(page)).toHaveCount(0);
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
  // Stock holdings is a page of the Stock market panel with its own View item.
  await openMenu(page, panelMenu(id === 'holdings' ? 'shares' : id));
  await page.locator('#game-menu').getByRole('button', { name: labels[id][language === 'ja' ? 1 : 0], exact: true }).click();
}
// The strip button of the group holding a task, and the group's open horizontal toolbar.
export const stripButton = (page: Page, tool: Tool) => page.locator(`.tool-strip button[data-tools~="${tool}"]`);
export const toolFlyout = (page: Page) => page.locator('#tool-flyout');
// The strip's Trains button, whose toolbar holds the pages of the Trains panel.
export const fleetButton = (page: Page) => page.locator('.tool-strip button[data-strip="fleet"]');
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
// Opens exactly this task from the tool strip: its group's button opens the group's
// first task and toolbar, and choosing the task there closes the toolbar.
export async function openTask(page: Page, tool: Tool, tap = false) {
  const press = (target: Locator) => tap ? target.tap() : target.click();
  const group = toolStrip.find(b => b.members.includes(tool))!, button = stripButton(page, tool), canvas = page.locator('canvas.world-canvas');
  const open = await canvas.getAttribute('data-tool') === tool;
  if (group.items.length === 1) { if (!open) await press(button); }
  else {
    if (!open && !await toolFlyout(page).isVisible()) await press(button);
    if (!open || await toolFlyout(page).isVisible()) await press(toolFlyout(page).locator(`button[data-strip-item="${tool}"]`));
    await expect(toolFlyout(page)).toHaveCount(0);
  }
  await expect(canvas).toHaveAttribute('data-tool', tool);
  await expect(button).toHaveAttribute('aria-pressed', 'true');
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
  const group = menuGroups.find(g => g.items.some(i => i.target.kind === 'panel' && i.target.panel === id && !i.target.tab));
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
// P9-09: the Sound effects switch, a check box in Game → Settings → Music & sound effects (owner direction
// 15 December 2026), reached by its source menu item in either language. Clicking it is a real gesture,
// so switching on also starts audio output. Any open panel is closed, and so is Music & sound effects.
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
/** Advance a paused clock one minute with the map's N shortcut: the command bar has no Step button, as in ExAV. */
export async function stepClock(page: Page) {
  // The shortcut is dropped while another clock command is pending; the clock toggle shows that.
  await expect(page.locator('.clock-toggle')).toBeEnabled();
  const canvas = page.locator('canvas.world-canvas');
  await canvas.focus();
  await canvas.press('n');
}
/** Wait for the inspector to show a completed city building: a name without the construction-site prefix and no progress line. */
export async function expectCompletedCity(page: Page, text: { cityConstructionSite: string }) {
  const name = page.getByTestId('city-building-name');
  await expect(name).toBeVisible();
  await expect(name).not.toContainText(text.cityConstructionSite);
  await expect(page.getByTestId('city-progress')).toHaveCount(0);
}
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
/** Store measurements alongside the current run, grouped by behavior. */
export async function evidenceDirectory(category: string) {
  const directory = join(process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE!, category);
  await mkdir(directory, { recursive: true });
  return directory;
}
