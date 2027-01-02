// P9-12: remaining inspectors and management residue — the land-value controller window, the road-extension
// menu items, the station right click and the delivery record that binds every P9-12 action.
import { menuItem, panels, registry } from '../src/lib/game-ui.ts';
import { roadExtensions } from '../src/lib/road-extensions.ts';
import { messages } from '../src/lib/localization.ts';
import { terrainDescription } from '../src/lib/ground-cover.ts';
import { groundLabel } from '../src/lib/building-catalog.ts';
import { groundCatalogDefinitions } from '../src/lib/land-edit.ts';
import type { ReadState } from '../src/lib/session-client.ts';
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };

const record = delivery.slices['P9-12'];
const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };
const LAND = 'core/world/development/LandValueInspectorPlugin.cs';
const ACCESSORY = 'plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/MenuContributionImpl.cs';
const CARS = 'plugins/jp.co.tripod.chiname.lib/src/DummyCars/MenuContributionImpl.cs';

Deno.test('View → Land value inspection opens its own panel, as ExAV opens the LandValueInspector controller window', () => {
  const item = menuItem(LAND) ?? fail('Land value item missing');
  same(item.target, { kind: 'panel', panel: 'landValue' }, 'menu target');
  same(panels.landValue, 'menuLandValue', 'panel title is the menu label (地価の検査), so the item toggles the panel');
  same(registry.landValue, { kind: 'panel', panel: 'landValue', labelKey: 'menuLandValue', icon: 'window', availability: 'live' }, 'registry: every role');
  same([messages.en.menuLandValue, messages.ja.menuLandValue], ['Land value inspection', '地価の検査'], 'source caption');
});

// Owner direction 29 December 2026: Accessories opens its own task, as RoadAccessory opens its ControllerForm (it was
// folded into Road construction by P9-03-A14). STRETCH-ROAD-CARS: Cars opens the Cars task.
Deno.test('Road → Accessories and Road → Cars open their own tasks', () => {
  const accessory = menuItem(ACCESSORY) ?? fail('Road extension item missing: ' + ACCESSORY);
  same(accessory.target, { kind: 'tool', tool: 'accessory' }, ACCESSORY);
  same(accessory.sources, [ACCESSORY], ACCESSORY);
  const cars = menuItem(CARS) ?? fail('Road extension item missing: ' + CARS);
  same(cars.target, { kind: 'tool', tool: 'car' }, CARS);
  same(cars.sources, [CARS], CARS);
  same(roadExtensions.map(e => [e.sourceType, e.count]), [['roadAccessory', 0], ['DummyCar', 28]], 'road extension catalogs');
});

Deno.test('the land value panel and the inspector use reviewed English and Japanese wording', () => {
  const en = messages.en;
  same([en.landOwned, en.landUnowned], ['Owned by your company', 'Unowned land'], 'land ownership');
  same([en.cityOwnership, en.cityOwnedByCompany, en.cityUnowned], ['Owner', 'Your company', 'None'], 'building ownership');
  same([en.citySubsidiary, en.citySubsidiaryOwned, en.citySubsidiaryOnSale, en.citySubsidiaryNotForSale],
    ['Market status', 'Available to sell', 'For sale', 'Not listed'], 'property market availability');
  for (const key of ['landValueProbeHint', 'landValueProbeUnavailable', 'landValuePointed', 'landUnowned', 'stationInformation', 'landValue'] as const) {
    if (!messages.en[key]?.trim() || !messages.ja[key]?.trim() || messages.en[key] === messages.ja[key]) fail('Missing or untranslated ' + key);
  }
  // ExAV's own label text: カーソルを移動して地価を表示.
  if (!messages.ja.landValueProbeHint.startsWith('カーソルを移動して地価を表示')) fail('JA hint no longer carries the source label');
});

Deno.test('the P9-12 record binds all 42 closure actions and closes its five rows', () => {
  same([record.counts.residue, record.counts.closure, record.counts.consumerTexts], [0, 42, 16], 'denominators');
  same(record.actions.length, 42, 'actions');
  same([...new Set(record.actions.map(a => a.binding))].sort(), Object.keys(record.witnesses).sort(), 'every witness binds an action');
  same(record.rows.map(r => [r.id, r.status]), [['MAN-A13', 'closed'], ['MAN-A20', 'closed'], ['MAN-E03', 'closed'], ['MAN-W10', 'closed'], ['DEV-A07', 'closed']], 'rows');
  same(record.adaptations.map(a => a.id), ['P9-12-A01', 'P9-12-A02', 'P9-12-A03', 'P9-12-A04', 'P9-12-A05', 'P9-12-A06'], 'adaptations');
});

Deno.test('the selected terrain names its ground cover, below any picked surface', async () => {
  const load = async (name: string): Promise<ReadState> => JSON.parse(await Deno.readTextFile(new URL(`./fixtures/${name}.snapshot.json`, import.meta.url)));
  const at = { x: 14, y: 12, z: 2 }, bare = { x: 10, y: 10, z: 2 };
  for (const locale of ['en', 'ja'] as const) {
    const text = messages[locale];
    for (const name of ['static-ground', 'ricefield']) {
      const read = await load(name), recipeId = read.mixed!.city!.ground[0].definition.recipeId;
      const label = groundLabel(groundCatalogDefinitions.find(d => d.reference.recipeId === recipeId)!, text, locale);
      same(terrainDescription(read, at, 'ground', locale), { terrain: text.terrainGround, cover: label }, `${name} ${locale}`);
      same(terrainDescription(read, bare, 'ground', locale), { terrain: text.terrainGround, cover: null }, `${name} bare ${locale}`);
      // Sea and cuts hide the ground, so the panel makes no claim about its cover.
      same(terrainDescription(read, at, 'water', locale), { terrain: text.terrainWater }, `${name} water ${locale}`);
      same(terrainDescription(read, at, 'underground', locale), { terrain: text.terrainUnderground }, `${name} cut ${locale}`);
    }
    // A pick between the trees reaches the ground, but the cell is still a forest.
    const forest = await load('forest'), cover = `${text.terrainForest} · ${text.treeCedar}`;
    for (const surface of ['ground', 'forest'] as const) same(terrainDescription(forest, at, surface, locale), { terrain: text.terrainGround, cover }, `forest ${surface} ${locale}`);
    const slope = structuredClone(forest);
    Object.assign(slope.terrain!.occupants[0], { ne: 1 });
    same(terrainDescription(slope, at, 'forest', locale), { terrain: text.terrainMountain, cover }, `sloped forest ${locale}`);
  }
});
