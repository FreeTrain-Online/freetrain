// P9-12: the remaining inspectors. Station.onClick/onRightClick (StationPropertyDialog / StationInformationWindow),
// the platform and other voxels ignoring a right click, View → 地価の検査 (LandValueInspector: the pointed ground's land
// value on hover, click or tap), Road → アクセサリ/自動車 on their empty disclosure, and the EN inspector "Owner" label on
// one line. EN desktop mouse Owner and JA 430 px touch Observer; the save never changes.
import { readFileSync } from 'node:fs';
import { assertExact } from './assertions.ts';
import { expect, test, type Page } from './fixtures.ts';
import { canonicalState as state, closePanel, exposeMapPoint, openMenu, openPanel, openTask, ready } from './browser-helpers.ts';
import { projectMapPoint } from './map-picking.ts';
import { pickStationObject } from './station-picking.ts';

const [en, ja] = ['en', 'ja'].map(l => JSON.parse(readFileSync(`src/locales/${l}/app.json`, 'utf8')));
const ACCESSORY = 'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs';
const CARS = 'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs';
test.use({ hasTouch: true, actionTimeout: 15_000 });
const save = async (p: Page) => (await p.request.get('/api/saves/download')).body();
async function upload(p: Page, file: string, language = 'en') {
  const s = await state(p);
  expect((await p.request.post('/api/saves/upload?expectedWorldEpoch=' + s.worldEpoch, { data: readFileSync(file) })).ok()).toBe(true);
  await ready(p, language);
}
// The screen point over a ground tile's top face.
async function ground(p: Page, at: { x: number; y: number; z: number }) {
  const center = Math.floor(((await state(p)).map.height - 1) / 2);
  const q = { x: 16 * (at.x - center + at.y) + 16, y: 8 * (at.y - at.x + center) - 16 * at.z + 8 };
  return exposeMapPoint(p, (await projectMapPoint(p, q)).point);
}
const landReply = (p: Page) => p.waitForResponse(r => r.url().includes('/api/land/preview') && r.request().method() === 'POST');
const panelTitle = (p: Page) => p.locator('#primary-panel h2');
// A label split across lines has more than one client rect.
const lines = (p: Page, label: string) => p.locator('.primary-panel .details dt', { hasText: label }).first()
  .evaluate(e => { const r = document.createRange(); r.selectNodeContents(e); return new Set([...r.getClientRects()].map(c => Math.round(c.top))).size; });

test('P9-12 EN station click and right click, city right click, Owner label, land value by hover, road extension menus', async ({ page }) => {
  test.setTimeout(150000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  await upload(page, 'tests/fixtures/city-v16.json');
  const initial = await save(page), s = await state(page);
  // An unowned building: its long ownership value squeezed the label column in P7.
  const station = s.mixed.stationGraph.buildings[0], building = s.mixed.city.structures.find((b: { owned: boolean }) => !b.owned);

  // Station.onClick → StationPropertyDialog: the station's inspector.
  const at = await pickStationObject(page, station, en, false);
  await expect(panelTitle(page)).toHaveText(en.selectionInspector);
  await expect(page.getByLabel(en.stationName, { exact: true })).toHaveValue(station.name);
  await expect(page.locator('#primary-panel h2')).toBeFocused();
  // Station.onRightClick → StationInformationWindow: the same inspector, at Station information.
  await closePanel(page); await expect(page.locator('.primary-panel')).toHaveCount(0);
  await page.mouse.click(at.x, at.y, { button: 'right' });
  await expect(panelTitle(page)).toHaveText(en.selectionInspector);
  await expect(page.locator('.primary-panel .station-information h3')).toBeFocused();
  await expect(page.getByTestId('station-information-name')).toContainText(`${station.name} · #${station.id}`);
  await expect(page.locator('.primary-panel .station-information h3')).toBeInViewport();
  // A right click on the open station again keeps the inspector and returns focus to its information.
  await page.locator('#primary-panel h2').focus();
  await page.mouse.click(at.x, at.y, { button: 'right' });
  await expect(page.locator('.primary-panel .station-information h3')).toBeFocused();

  // Commercial/VarHeightBuilding.onRightClick return false: nothing opens. A left click inspects it, and
  // the EN "Owner" label stays one word on one line (P7 "Owne r"), at desktop and phone widths.
  const desktop = page.viewportSize()!;
  for (const size of [desktop, { width: 430, height: 860 }]) {
    await page.setViewportSize(size);
    const city = await pickStationObject(page, building, en, false);
    await expect(page.getByTestId('city-ownership')).toHaveText(en.cityUnowned);
    await expect(page.getByTestId('city-subsidiary')).toHaveText(en.citySubsidiaryNotForSale);
    await expect(page.getByRole('button', { name: en.cityBuyProperty, exact: true })).toBeDisabled();
    await expect(page.getByTestId('city-land-value')).toHaveText(/^¥[\d,]+$/);
    await expect(page.getByTestId('land-inspector')).toHaveCount(0);
    await expect(page.locator('.primary-panel')).not.toContainText(en.landUnowned);
    expect(await lines(page, en.cityOwnership)).toBe(1);
    await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/inspectors-en-owner-${size.width}.png` });
    await closePanel(page);
    await page.mouse.click(city.x, city.y, { button: 'right' });
    await expect(page.locator('.primary-panel')).toHaveCount(0);
  }
  await page.setViewportSize(desktop);

  // View → Land value inspection: the hint, then the pointed ground and its value on hover.
  const mapReply = page.waitForResponse(r => r.url().includes('/api/land/values') && r.request().method() === 'POST');
  await openPanel(page, 'landValue');
  await expect(panelTitle(page)).toHaveText(en.menuLandValue);
  // The heatmap: one value per storage column, painted once the scene is prepared, with its fixed legend.
  const heat = await (await mapReply).json();
  expect([heat.horizontalSize, heat.verticalSize, heat.values.length]).toEqual([s.map.width, s.map.height, s.map.width * s.map.height]);
  const canvas = page.locator('canvas.world-canvas');
  await expect(canvas).toHaveAttribute('data-land-value-map', new RegExp(`^${s.worldEpoch}/`));
  await expect(canvas).toHaveAttribute('data-presentation', 'ready');
  await expect(page.getByTestId('land-value-legend').locator('li')).toHaveCount(9);
  await expect(page.getByTestId('land-value-legend')).toContainText(en.landValueLegendNone);
  await expect(page.getByTestId('land-value-legend')).toContainText('¥360+');
  await expect(page.getByTestId('land-value-inspection')).toContainText(en.landValueProbeHint);
  // Nothing pointed yet: the readout's labels with no value.
  await expect(page.getByTestId('land-inspector-fallback')).toContainText(`${en.landValue}—`);
  await expect(page.getByTestId('land-value-inspection')).not.toContainText(en.landUnowned);
  for (const cell of [{ x: 20, y: 20, z: 2 }, { x: 24, y: 21, z: 2 }]) {
    const point = await ground(page, cell), reply = landReply(page);
    await page.mouse.move(point.x, point.y);
    const body = await (await reply).json();
    expect(body.query.action).toBe('inspect');
    const a = body.query.anchor;
    await expect(page.getByTestId('land-probe-position')).toHaveText(`${en.landValuePointed}: ${a.x}, ${a.y}, ${a.z}`);
    await expect(page.getByTestId('land-current-value')).toHaveText(`¥${BigInt(body.cells[0].value).toLocaleString('en')}`);
    if (body.cells[0].status === 'vacant') await expect(page.getByTestId('land-value-inspection')).toContainText(en.landUnowned);
    // The heatmap reads the same World.landValue as the readout.
    expect(heat.values).toContain(Number(body.cells[0].value));
  }
  await page.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/inspectors-en-land-value.png` });
  // A click reports too and never selects: the panel stays (P9-12-A03).
  const clicked = await ground(page, { x: 20, y: 20, z: 2 });
  await page.mouse.click(clicked.x, clicked.y);
  await expect(panelTitle(page)).toHaveText(en.menuLandValue);
  // Escape closes the panel, ending the inspection.
  await page.locator('canvas.world-canvas').focus(); await page.keyboard.press('Escape');
  await expect(page.locator('.primary-panel')).toHaveCount(0);
  // Closing it restores the normal scene.
  await expect(canvas).toHaveAttribute('data-land-value-map', '');
  await expect(canvas).toHaveAttribute('data-presentation', 'ready');

  // The bundled plugins declare no road accessory, so the menu omits that task and Road
  // construction's card says so; Road → Cars opens the Cars task (STRETCH-ROAD-CARS).
  await openMenu(page, 'road');
  await expect(page.locator(`#game-menu button[data-menu-source~="${CARS}"]`)).toBeVisible();
  await expect(page.locator(`#game-menu button[data-menu-source~="${ACCESSORY}"]`)).toHaveCount(0);
  await page.keyboard.press('Escape');
  await openTask(page, 'road');
  const disclosure = page.getByTestId('road-extensions');
  await expect(disclosure).toBeVisible();
  await disclosure.locator('summary').click(); await expect(disclosure).toHaveAttribute('open', '');
  await expect(disclosure.getByTestId('road-extension-roadAccessory')).toHaveText(en.roadExtensionNone);
  await expect(disclosure.getByTestId('road-extension-DummyCar')).toHaveText('28');
  await expect(disclosure.getByRole('button')).toHaveCount(0);
  await disclosure.locator('summary').click(); await expect(disclosure).not.toHaveAttribute('open', '');
  await openMenu(page, 'road');
  await page.locator(`#game-menu button[data-menu-source~="${CARS}"]`).click();
  await expect(page.getByRole('region', { name: en.roadCarTask })).toBeVisible();
  await assertExact(await save(page), initial, 'inspection never changes the save');
  expect(errors).toEqual([]);
});

test('P9-12 JA 430 px touch Observer land value by tap and a platform right click', async ({ page, browser, baseURL }) => {
  test.setTimeout(150000);
  const errors: string[] = []; page.on('pageerror', e => errors.push(String(e)));
  await page.goto('/'); await ready(page);
  await upload(page, 'tests/fixtures/city-v16.json');
  const initial = await save(page);
  const context = await browser.newContext({ baseURL, viewport: { width: 430, height: 860 }, isMobile: true, hasTouch: true }), peer = await context.newPage();
  peer.on('pageerror', e => errors.push(String(e)));
  try {
    await peer.addInitScript(() => localStorage.setItem('freetrain-online.locale', 'ja'));
    expect((await peer.request.post('/api/access', { data: { secret: 'observer-test' } })).ok()).toBe(true);
    await peer.goto('/'); await ready(peer, 'ja');
    await openMenu(peer, 'view', true);
    await peer.locator(`#game-menu button[data-menu-source~="core/world/development/LandValueInspectorPlugin.cs"]`).tap();
    await expect(panelTitle(peer)).toHaveText(ja.menuLandValue);
    await expect(peer.getByTestId('land-value-inspection')).toContainText(ja.landValueProbeHint);
    await peer.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/inspectors-ja-land-value-hint.png` });
    const point = await ground(peer, { x: 20, y: 20, z: 2 }), reply = landReply(peer);
    await peer.touchscreen.tap(point.x, point.y);
    const body = await (await reply).json(), a = body.query.anchor;
    await expect(panelTitle(peer)).toHaveText(ja.menuLandValue);
    await expect(peer.getByTestId('land-probe-position')).toHaveText(`${ja.landValuePointed}: ${a.x}, ${a.y}, ${a.z}`);
    await expect(peer.getByTestId('land-current-value')).toHaveText(`¥${BigInt(body.cells[0].value).toLocaleString('ja')}`);
    await expect(peer.getByTestId('land-inspector')).toBeInViewport();
    await expect(peer.getByTestId('land-value-legend')).toContainText(ja.landValueLegendNone);
    await expect(peer.locator('canvas.world-canvas')).toHaveAttribute('data-land-value-map', /\//);
    expect(await peer.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await peer.screenshot({ path: `${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/inspectors-ja-land-value.png` });
    // The menu item toggles the panel closed.
    await openMenu(peer, 'view', true);
    await peer.locator(`#game-menu button[data-menu-source~="core/world/development/LandValueInspectorPlugin.cs"]`).tap();
    await expect(peer.locator('.primary-panel')).toHaveCount(0);
  } finally { await context.close(); }
  await assertExact(await save(page), initial, 'land value inspection never changes the save');

  // Platform.onRightClick is empty and the platform voxels return false: a right click on a platform opens nothing.
  await upload(page, 'tests/fixtures/station-controller-v16.json');
  const stations = await save(page), platform = (await state(page)).mixed.stationGraph.platforms[0];
  const at = await pickStationObject(page, platform, en, false);
  await expect(page.getByTestId('platform-properties')).toHaveAttribute('data-platform-id',platform.id);
  await closePanel(page);
  await page.mouse.click(at.x, at.y, { button: 'right' });
  await expect(page.locator('.primary-panel')).toHaveCount(0);
  await assertExact(await save(page), stations, 'a platform right click never changes the save');
  expect(errors).toEqual([]);
});
