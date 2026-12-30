import { bundledCatalog, bundledMediaBytes } from './helpers/prepared-content.ts';
// P9-13: installed content (PluginListDialog), About (AboutDialog, P9-D006), rejected-save guidance
// (MAN-A21/O10) and attribution (MAN-O15) against the pinned sources and the delivery record.
import { menuGroups, registry } from '../src/lib/game-ui.ts';
import { messages } from '../src/lib/localization.ts';
import { saveFormatVersion } from '../src/lib/app-identity.ts';
import { aboutLines, bundledIdentity, deadHomepages, bundledPluginRows, diagnoseSave, excludedPlugins, initialPluginSort, installedPacks, lineage,
  lineageIcons, nextPluginSort, packPluginRows, portIcon, portLineage, readSaveIdentity, sortPlugins, type AboutLabels, type PluginRow } from '../src/lib/content-diagnostics.ts';
import { creditSections } from '../src/lib/credits.ts';
import { sha256 } from '../src/lib/content-recipes.ts';
const catalog = bundledCatalog() as any;
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };

const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };
const root = new URL('../../', import.meta.url);
const read = (path: string) => Deno.readTextFileSync(new URL(path, root));
const record = delivery.slices['P9-13'];

Deno.test('Help → Plugin list and Help → About sit at their menu positions with EN/JA labels', () => {
  const sources = (id: string) => menuGroups.find(g => g.id === id)!.items.flatMap(i => i.sources);
  const file = sources('file'), help = sources('help');
  // ExAV File: 新規作成, 開く, 保存, -, プラグイン一覧, -, MRU, -, 終了. Help: オンラインヘルプ, FreeTrain Ex Avについて.
  // Owner direction 9 December: プラグイン一覧 moves from File to Help, between Help and About.
  // Owner direction 25 December: the map image is a File item, before 終了, as in ExAV.
  if (file.includes('menuItem_listPlugins')) fail('Plugin list is still in File');
  same(help.slice(0, 3), ['menuItem_onlineHelp', 'menuItem_listPlugins', 'menuItem_About'], 'Help order');
  same(file.slice(-2), ['port:download-map', 'menuQuit'], 'File order');
  for (const key of ['menuInstalledPlugins', 'installedPluginsTitle', 'menuAbout'] as const)
    if (!messages.en[key]?.trim() || !messages.ja[key]?.trim()) fail('Missing label ' + key);
  same([messages.ja.installedPluginsTitle, messages.ja.menuInstalledPlugins], ['インストールされているプラグイン', 'プラグイン一覧'], 'source wording');
  same([registry.plugins.kind, registry.about.kind], ['action', 'action'], 'registry');
});

const rows = (entries: [string, string][]): PluginRow[] => entries.map(([title, author], i) =>
  ({ title, author, homepage: '', id: 'p' + i, set: 's', dependencies: [] }));
Deno.test('column sorting follows ListViewItemComparer: same column flips, another column ascends, ties keep load order', () => {
  same(initialPluginSort, { column: 'id', descending: false }, 'plugin ID ascending at open');
  same(nextPluginSort(initialPluginSort, 'id'), { column: 'id', descending: true }, 'same column flips');
  same(nextPluginSort({ column: 'id', descending: true }, 'author'), { column: 'author', descending: false }, 'another column ascends');
  const list = rows([['b', ''], ['a', 'Alice'], ['b', 'Bob'], ['c', '']]);
  same(sortPlugins(list, { column: 'title', descending: false }, 'en').map(r => r.id), ['p1', 'p0', 'p2', 'p3'], 'ascending, stable');
  same(sortPlugins(list, { column: 'title', descending: true }, 'en').map(r => r.id), ['p3', 'p0', 'p2', 'p1'], 'descending, stable');
  same(sortPlugins(list, { column: 'author', descending: false }, 'en').map(r => r.author), ['', '', 'Alice', 'Bob'], 'empty authors first');
});

Deno.test('the bundled set lists its ExAV plugins and the FreeTrain Online plugins with manifest metadata', () => {
  const en = bundledPluginRows(catalog, 'en'), ja = bundledPluginRows(catalog, 'ja');
  same(en.map(r => r.id), catalog.pluginOrder, 'load order');
  same(en.length, 47, 'selected plugins');
  const by = (list: PluginRow[], id: string) => list.find(r => r.id === id) ?? fail('missing ' + id);
  same([by(ja, 'SpeedLimit').title, by(en, 'SpeedLimit').title], ['速度制限モジュール', 'Speed Limit Module'], 'title overlay');
  same([by(ja, 'online.freetrain.road.cars').title, by(en, 'online.freetrain.road.cars').title], ['自動車', 'Cars'], 'original plugin title');
  if (!en.some(r => r.id === 'online.freetrain.rail.singletrack')) fail('Missing single-track signal plugin');
  same(by(ja, 'org.kohsuke.freetrain.road.dh').homepage, 'Offline', 'homepage text as declared');
  same(by(ja, 'org.kohsuke.freetrain.music').author, '', 'root <author> only, never a contribution\'s');
  if (en.some(r => r.id === 'jp.co.tripod.chiname.lib.generic')) fail('Retired generic plugin listed');
  if (en.some(r => r.id === 'jp.co.tripod.chiname.financial.bank' || r.id === 'jp.co.tripod.chiname.financial.stockmarket')) fail('Retired financial plugin listed');
  if (en.some(r => r.id === 'foobarbazer.Mountain2')) fail('Retired Mountain2 plugin listed');
  if (en.some(r => r.id === 'jp.co.tripod.chiname.lib')) fail('Retired chiname.lib plugin listed');
  if (en.some(r => r.id === 'jp.co.tripod.chiname.lib.halfvoxel')) fail('Retired lib.halfvoxel plugin listed');
  for (const retired of ['org.kohsuke.freetrain.land.bulldoze', 'org.kohsuke.freetrain.music.a4mem', 'org.kohsuke.freetrain.tc.manual', 'org.kohsuke.freetrain.tools.dbgwnd', 'org.kohsuke.freetrain.tools.lvinspect', 'org.kohsuke.freetrain.tools.terrainloader'])
    if (en.some(r => r.id === retired)) fail(`Retired ${retired} plugin listed`);
  same(by(en, 'system').dependencies, [], 'system has none');
  if (en.some(r => r.set !== bundledIdentity.id)) fail('set');
  same(excludedPlugins(catalog, 'ja').map(p => p.id), [], 'excluded');
  same(packPluginRows({ packId: 'fixture-one', source: { revision: 'fixture-revision' },
    plugins: [{ id: 'x', title: 'X', author: 'A', homepage: 'h', dependencies: ['system'] }] }, 'ja'),
    [{ title: 'X', author: 'A', homepage: 'h', id: 'x', set: 'fixture-one', dependencies: ['system'] }], 'optional rows');
});

const fixture = () => new Blob([read('web/tests/fixtures/city-v16.json')]);
const saved = async (edit: (s: Record<string, unknown>) => void) => {
  const s = JSON.parse(read('web/tests/fixtures/city-v16.json')); edit(s); return readSaveIdentity(new Blob([JSON.stringify(s)]));
};
Deno.test('a rejected save is explained from its head against the installed content, without importing it', async () => {
  const installed = installedPacks([]);
  const current = (await readSaveIdentity(fixture()))!;
  same([current.saveVersion, current.ruleset, current.contentVersion], [16, 'mixed-railway-1', 'mixed-railway-content-1'], 'head identity');
  same(diagnoseSave(current, installed, saveFormatVersion).verdict, 'contents', 'everything installed: the contents were rejected');
  const missing = (await saved(s => { (s.requiredPacks as unknown[]).push({ id: 'fixture-x', version: '3' }); }))!;
  const m = diagnoseSave(missing, installed, saveFormatVersion);
  same([m.verdict, m.packs.map(p => p.status)], ['content', ['installed', 'missing']], 'missing pack');
  same(diagnoseSave(missing, installedPacks([{ id: 'fixture-x', version: '3' }]), saveFormatVersion).verdict, 'contents', 'enabled optional pack');
  const other = (await saved(s => { (s.requiredPacks as { version: string }[])[0].version = '1'; }))!;
  same(diagnoseSave(other, installed, saveFormatVersion).packs[0], { pack: other.requiredPacks![0], status: 'otherVersion', installed: [bundledIdentity] }, 'other version');
  const older = (await saved(s => { s.saveVersion = 12; }))!;
  same([diagnoseSave(older, installed, saveFormatVersion).format, diagnoseSave(older, installed, saveFormatVersion).verdict], ['older', 'format'], 'older');
  same(diagnoseSave((await saved(s => { s.saveVersion = 17; }))!, installed, saveFormatVersion).format, 'newer', 'newer');
  same(diagnoseSave((await saved(s => { s.ruleset = 'legacy-exav'; }))!, installed, saveFormatVersion).verdict, 'rules', 'rules');
  same(await readSaveIdentity(new Blob(['not a save'])), undefined, 'unreadable');
  // Only the head is read: a large tail is never parsed.
  const big = new Blob([read('web/tests/fixtures/city-v16.json').slice(0, 400), 'x'.repeat(1 << 20)]);
  same((await readSaveIdentity(big))!.requiredPacks, current.requiredPacks, 'head only');
});

Deno.test('About shows build, protocol, save format and world rules, and never a VRAM figure or plugin sets (P9-D006)', () => {
  const labels: AboutLabels = { build: 'Version', protocol: 'Protocol', saveFormat: 'Save format', worldRules: 'World rules', none: 'None' };
  const identity = { app: 'FreeTrain Online', build: 'abc', protocol: 20, saveFormat: saveFormatVersion, world: true, ruleset: 'mixed-railway-1',
    contentVersion: 'mixed-railway-content-1' };
  same(aboutLines(identity, labels), [['Version', 'abc'], ['Protocol', '20'], ['Save format', String(saveFormatVersion)],
    ['World rules', 'mixed-railway-1 · mixed-railway-content-1']], 'identity lines');
  // The connect dialog has no world: only the build lines.
  same(aboutLines({ app: 'FreeTrain Online', build: 'abc', protocol: 20, saveFormat: saveFormatVersion }, labels).map(([k]) => k),
    ['Version', 'Protocol', 'Save format'], 'connect dialog lines');
  const about = read('web/src/AboutDialog.svelte');
  if (/VRAM|deviceMemory|WEBGL_debug_renderer_info/.test(about)) fail('VRAM figure');
  same(saveFormatVersion, Number(read('src/FreeTrain.Online.Persistence/SaveCodec.cs').match(/public const int Version = (\d+);/)![1]), 'SaveCodec.Version');
});

Deno.test('attribution matches the recorded lineage and consolidated plugin notice (MAN-O15)', async () => {
  same(lineage, record.lineage, 'About lineage');
  same(lineage.map(l => lineageIcons[l.product]), ['/ui/about-freetrain.png', '/ui/about-freetrain-ex.png', '/ui/about-freetrain-exav.png'], 'lineage icons');
  for (const icon of [...Object.values(lineageIcons), portIcon]) Deno.statSync(new URL('web/public' + icon, root));
  const license = read('web/src/LicenseDialog.svelte'), readme = read('plugins/README.md').replace(/\s+/g, ' ');
  // The lineage holders are credited in the consolidated plugin README.
  const squash = (s: string) => s.replace(/[ -]/g, '').toLowerCase();
  for (const [year, holder] of [['2005', 'C477'], ['2008', 'FreeTrainEx-Aver Project']]) {
    if (!readme.includes(`${holder} et al.`)) fail('plugin README lost ' + holder);
    if (!lineage.some(l => String(l.since) === year && squash(l.holder) === squash(holder))) fail('About lineage lost ' + holder);
  }
  same([...deadHomepages], [lineage[1].url, lineage[2].url], 'dead homepages are the two sourceforge.jp projects');
  if (/Copyright \(C\)|59 Temple Place/.test(read('web/src/AboutDialog.svelte') + license)) fail('duplicated notice');
  same(portLineage.url, 'https://github.com/FreeTrain-Online/freetrain', 'project URL');
  // The bundled README is served byte-identical and License embeds the distribution license.
  for (const notice of catalog.notices) {
    const bytes = bundledMediaBytes(notice.url);
    same(await sha256(bytes), notice.sha256, notice.path);
  }
  const pluginReadme = catalog.notices.find((n: any) => n.path === 'README.md')!;
  same(await sha256(Deno.readFileSync(new URL('plugins/README.md', root))), pluginReadme.sha256, 'plugins/README.md');
  if (!license.includes("../../COPYING.txt?raw")) fail('License text source');
  for (const entry of Deno.readDirSync(new URL('doc/notices/', root)))
    if (entry.isDirectory && !license.includes(`doc/notices/${entry.name}/`)) fail('Third-party notice not in License: ' + entry.name);
  // Credits names the author in both scripts. The browser test checks the homepage in About's lineage.
  const sections = creditSections(messages.en);
  same(sections.map(section => section.title), [
    'FreeTrain Developers', 'FreeTrain EX A-version Developers',
    'FreeTrain SE Developers', 'FreeTrain Online Developers',
  ], 'English credits headings');
  same(creditSections(messages.ja).map(section => section.title), [
    'FreeTrainの開発チーム', 'FreeTrain EX A-versionの開発チーム',
    'FreeTrain SEの開発チーム', 'FreeTrain Onlineの開発チーム',
  ], 'Japanese credits headings');
  same(sections[0].names[0], { ja: '川口耕介', roman: lineage[0].holder },
    'Creator opens the FreeTrain roster in both scripts');
  same(sections.flatMap(section => section.names).filter(name => typeof name !== 'string' && name.ja === '川口耕介').length,
    1, 'Creator appears once');
  // One name per line: a Japanese name always carries its romanization (an alias in brackets, as 477's, needs none),
  // and nobody is listed twice in a section.
  for (const { title, names } of sections) {
    const lines = names.map(n => typeof n === 'string' ? n : `${n.ja} / ${n.roman}`);
    if (!lines.length || new Set(lines).size !== lines.length) fail('Credits section ' + title);
    for (const n of names) if (/[^\x20-\x7e]/.test(typeof n === 'string' ? n.replace(/ \(.*\)$/, '') : n.roman))
      fail('Credits name without romanization in ' + title);
  }
  // FreeTrain/core/res/splash.jpg in https://github.com/rdmark/FreeTrainSE.
  same(await sha256(Deno.readFileSync(new URL('web/public/ui/credits-splash.jpg', root))),
    '57e39a4ff1fb382cd68d7abc91a6fe5a57be93730d5c61fb6445253c5110853e', 'Credits background is the original splash');
});

Deno.test('the delivery record binds every P9-13 action, row and text', () => {
  same([record.counts.residue, record.counts.closure, record.counts.consumerTexts, record.counts.bundledPlugins, record.counts.manifests, record.counts.excludedPlugins],
    [21, 1, 133, 55, 57, 2], 'denominators');
  same(record.adaptations.map(a => a.id), Array.from({ length: 8 }, (_, i) => `P9-13-A0${i + 1}`), 'adaptations');
  same(record.findings.map(f => f.id), ['P9-13-F001', 'P9-13-F002'], 'findings');
  same(record.rows.filter(r => r.status === 'closed').map(r => r.id).sort(), ['DEV-P27', 'MAN-D05', 'MAN-E14', 'MAN-O11', 'MAN-O15'], 'closed rows');
  same(record.saveFormat, saveFormatVersion, 'save format');
  same(new Set(record.actions.map(a => a.binding)).size, Object.keys(record.witnesses).length, 'every destination bound');
});
