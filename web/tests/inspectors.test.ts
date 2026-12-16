// P9-12: remaining inspectors and management residue — the land-value controller window, the road-extension
// menu items, the station right click and the delivery record that binds every P9-12 action.
import { menuItem, panels, registry } from '../src/lib/game-ui.ts';
import { roadExtensions } from '../src/lib/road-extensions.ts';
import { messages } from '../src/lib/localization.ts';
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

// P9-03-A14 (owner direction 9 December): Accessories folds into Road construction, whose task card holds the disclosure.
// STRETCH-ROAD-CARS: Cars opens its own task, as DummyCars opens its ControllerForm.
Deno.test('Road → Accessories folds into Road construction; Road → Cars opens the Cars task', () => {
  const accessory = menuItem(ACCESSORY) ?? fail('Road extension item missing: ' + ACCESSORY);
  same(accessory.target, { kind: 'tool', tool: 'road' }, ACCESSORY);
  same(accessory.sources[0], 'core/framework/MainWindow.cs#road', ACCESSORY);
  const cars = menuItem(CARS) ?? fail('Road extension item missing: ' + CARS);
  same(cars.target, { kind: 'tool', tool: 'car' }, CARS);
  same(cars.sources, [CARS], CARS);
  same(roadExtensions.map(e => [e.sourceType, e.count]), [['roadAccessory', 0], ['DummyCar', 28]], 'road extension catalogs');
});

Deno.test('the land value panel and the inspector use reviewed English and Japanese wording', () => {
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
