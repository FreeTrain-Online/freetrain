// P9-14: ExAV ConfigDialog / GlobalOptions closure. Replays the P9-02 option fixtures through the production defaults,
// the per-field fallback and the storage-failure path, and checks the delivery record against the modules.
import assert from 'node:assert/strict';
import fixtures from '../../doc/parity/workflow-fixtures.json' with { type: 'json' };
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };
import { labelFont, labelPixels, labelSizeRange, loadNameLabels, resolveNameLabels } from '../src/lib/name-labels.ts';
import { defaultStationLabels, initialStationLabels, legacyStationLabelKey, persistStationLabels, resolveStationLabels, stationLabelKey } from '../src/lib/station-labels.ts';
import { defaultTrainLabels, initialTrainLabels, legacyTrainLabelKey, persistTrainLabels, trainLabelKey } from '../src/lib/train-information.ts';
import { defaultRailwayDisplay, loadRailwayDisplay, railwayDisplayKey, resolveRailwayDisplay, saveRailwayDisplay } from '../src/lib/railway-display.ts';
import { registry } from '../src/lib/game-ui.ts';
import { messages } from '../src/lib/localization.ts';

const record = delivery.slices['P9-14'];
const source = (field: string) => fixtures.groups.options.cases.find(c => c.input.field === field && !('stored' in c.input))!.expected.source.default;
const memory = (entries: Record<string, string> = {}) => {
  const data = new Map(Object.entries(entries));
  return { getItem: (k: string) => data.get(k) ?? null, setItem: (k: string, v: string) => { data.set(k, v); }, data };
};
const refusing = { getItem: () => { throw new Error('blocked'); }, setItem: () => { throw new Error('quota'); } };

Deno.test('name labels and poles keep the GlobalOptions defaults of the P9-02 fixtures', () => {
  const font = (value: string) => { const [family, size] = value.split(', '); return { family, size: Number(size.replace('pt', '')) }; };
  const rgb = (value: number) => `#${(value & 0xffffff).toString(16).padStart(6, '0')}`;
  assert.equal(defaultStationLabels.visible, source('drawStationNames'));
  assert.equal(defaultTrainLabels.visible, source('drawTrainNames'));
  assert.deepEqual(font(source('fontstringStationNames') as string), { family: 'ＭＳ Ｐゴシック', size: defaultStationLabels.size });
  assert.deepEqual(font(source('fontstringTrainNames') as string), { family: 'ＭＳ Ｐゴシック', size: defaultTrainLabels.size });
  assert.equal(defaultStationLabels.font, 'sans-serif'); assert.equal(defaultTrainLabels.font, 'sans-serif');
  assert.equal(defaultStationLabels.color, rgb(source('colorvalueStationNames') as number));
  assert.equal(defaultTrainLabels.color, rgb(source('colorvalueTrainNames') as number));
  // P9-14-F001: the source alpha byte is zero (a transparent brush); the port draws the colour opaque.
  assert.equal((source('colorvalueStationNames') as number) >>> 24, 0);
  assert.equal(defaultRailwayDisplay.poles, source('drawElectlicPoles'));
  assert.deepEqual(defaultRailwayDisplay, { poles: true, speedLimits: true });
  // FontDialog MinSize 8 / MaxSize 16, in points; 1 pt = 4/3 CSS px.
  assert.deepEqual(labelSizeRange, { min: 8, max: 16 });
  assert.equal(labelFont(defaultStationLabels), '10pt sans-serif');
  assert.equal(labelFont(defaultTrainLabels), '8pt sans-serif');
  assert.equal(labelPixels(12), 16);
});

Deno.test('each option field falls back on its own; refused storage keeps the choice and reports false', () => {
  assert.deepEqual(resolveStationLabels({ visible: false, font: 'cursive', size: 17, color: '#00ff00' }), { ...defaultStationLabels, visible: false, color: '#00ff00' });
  assert.deepEqual(resolveNameLabels({ size: 7.5 }, defaultTrainLabels), defaultTrainLabels);
  assert.deepEqual(resolveRailwayDisplay({ poles: false, speedLimits: 'no' }), { poles: false, speedLimits: true });
  assert.deepEqual(resolveRailwayDisplay(null), defaultRailwayDisplay);
  assert.deepEqual(loadRailwayDisplay(refusing), defaultRailwayDisplay);
  assert.deepEqual(initialStationLabels(refusing), defaultStationLabels);
  assert.deepEqual(initialTrainLabels(memory({ [trainLabelKey]: '{' })), defaultTrainLabels);
  assert.equal(saveRailwayDisplay({ poles: false, speedLimits: true }, refusing), false);
  assert.equal(persistStationLabels(defaultStationLabels, refusing), false);
  const store = memory();
  assert.equal(saveRailwayDisplay({ poles: false, speedLimits: true }, store), true);
  assert.deepEqual(JSON.parse(store.data.get(railwayDisplayKey)!), { poles: false, speedLimits: true });
  assert.deepEqual(loadRailwayDisplay(store), { poles: false, speedLimits: true });
  assert.equal(persistTrainLabels({ visible: true, font: 'serif', size: 16, color: '#123456' }, store), true);
  assert.deepEqual(initialTrainLabels(store), { visible: true, font: 'serif', size: 16, color: '#123456' });
});

Deno.test('the earlier CSS-pixel name records carry visibility, family and colour but take the source size', () => {
  const legacy = memory({ [legacyStationLabelKey]: JSON.stringify({ visible: false, font: 'monospace', size: 12, color: '#abcdef' }),
    [legacyTrainLabelKey]: JSON.stringify({ visible: true, font: 'serif', size: 30, color: '#fedcba' }) });
  assert.deepEqual(initialStationLabels(legacy), { visible: false, font: 'monospace', size: 10, color: '#abcdef' });
  assert.deepEqual(initialTrainLabels(legacy), { visible: true, font: 'serif', size: 8, color: '#fedcba' });
  // Once a v2 record exists it wins over the legacy one.
  legacy.data.set(stationLabelKey, JSON.stringify({ visible: true, font: 'serif', size: 14, color: '#000001' }));
  assert.deepEqual(initialStationLabels(legacy), { visible: true, font: 'serif', size: 14, color: '#000001' });
  assert.deepEqual(loadNameLabels('none', 'none-either', defaultTrainLabels, memory()), defaultTrainLabels);
});

Deno.test('View and Settings options are local registry entries with EN/JA labels and the source sample wording', () => {
  for (const id of ['poles-visible', 'speed-limits-visible', 'station-labels', 'station-label-font', 'station-label-size', 'station-label-color',
    'train-labels', 'train-label-font', 'train-label-size', 'train-label-color', 'hide-trees', 'bounding-boxes', 'message-style', 'sound'] as const)
    assert.equal(registry[id].availability, 'local', id);
  for (const key of ['stationNames', 'trainNames', 'stationNameSample', 'trainNameSample', 'preferencesSaveFailed', 'stationNameSize', 'trainNameSize'] as const)
    assert.ok(messages.en[key]?.trim() && messages.ja[key]?.trim(), key);
  // ConfigDialog's sample labels: 駅名サンプル / 列車名サンプル.
  assert.deepEqual([messages.ja.stationNameSample, messages.ja.trainNameSample], ['駅名サンプル', '列車名サンプル']);
  assert.match(messages.en.stationNameSize, /\(pt\)$/);
});

Deno.test('the P9-14 record binds every option field and the local defaults it states are the production ones', () => {
  assert.equal(record.counts.closure, 15);
  const fields = new Set(fixtures.groups.options.cases.map(c => c.input.field));
  assert.deepEqual(new Set(record.options.map(o => o.field)), fields);
  const byField = Object.fromEntries(record.options.map(o => [o.field, o]));
  assert.deepEqual(byField.fontstringStationNames.portDefault, [defaultStationLabels.font, defaultStationLabels.size]);
  assert.deepEqual(byField.fontstringTrainNames.portDefault, [defaultTrainLabels.font, defaultTrainLabels.size]);
  assert.equal(byField.drawElectlicPoles.key, railwayDisplayKey);
  assert.equal(byField.drawStationNames.key, stationLabelKey);
  assert.equal(byField.drawTrainNames.key, trainLabelKey);
  for (const o of record.options) assert.ok(['local', 'world-rule', 'native-only', 'retired'].includes(o.scope), o.field);
  assert.deepEqual(record.fontDialog, { MinSize: labelSizeRange.min, MaxSize: labelSizeRange.max, ShowColor: true, AllowVerticalFonts: false, FontMustExist: true });
});
