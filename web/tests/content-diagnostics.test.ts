// P9-13: installed content (PluginListDialog), About (AboutDialog, P9-D006), rejected-save guidance
// (MAN-A21/O10) and attribution (MAN-O15) against the pinned sources and the delivery record.
import { menuGroups, registry } from '../src/lib/game-ui.ts';
import { messages } from '../src/lib/localization.ts';
import { saveFormatVersion } from '../src/lib/app-identity.ts';
import { aboutLines, bundledIdentity, deadHomepages, bundledPluginRows, diagnoseSave, excludedPlugins, initialPluginSort, installedPacks, lineage,
  lineageIcons, nextPluginSort, packPluginRows, portIcon, portLineage, readSaveIdentity, sortPlugins, type AboutLabels, type PluginRow } from '../src/lib/content-diagnostics.ts';
import { sha256 } from '../src/lib/content-recipes.ts';
import catalog from '../../src/FreeTrain.Online.Content/bundled-v2.json' with { type: 'json' };
import delivery from '../../doc/parity/workflow-delivery.json' with { type: 'json' };

const fail = (message: string): never => { throw new Error(message); };
const same = (a: unknown, b: unknown, message: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) fail(`${message}: ${JSON.stringify(a)} != ${JSON.stringify(b)}`); };
const root = new URL('../../', import.meta.url);
const read = (path: string) => Deno.readTextFileSync(new URL(path, root));
const record = delivery.slices['P9-13'];

Deno.test('Help → Installed plugins and Help → About sit at their menu positions with EN/JA labels', () => {
  const sources = (id: string) => menuGroups.find(g => g.id === id)!.items.flatMap(i => i.sources);
  const file = sources('file'), help = sources('help');
  // ExAV File: 新規作成, 開く, 保存, -, プラグイン一覧, -, MRU, -, 終了. Help: オンラインヘルプ, FreeTrain Ex Avについて.
  // Owner direction 9 December: プラグイン一覧 moves from File to Help, between Help and About.
  if (file.includes('menuItem_listPlugins')) fail('Installed plugins is still in File');
  same(help.slice(0, 3), ['menuItem_onlineHelp', 'menuItem_listPlugins', 'menuItem_About'], 'Help order');
  for (const key of ['menuInstalledPlugins', 'installedPluginsTitle', 'menuAbout'] as const)
    if (!messages.en[key]?.trim() || !messages.ja[key]?.trim()) fail('Missing label ' + key);
  same([messages.ja.installedPluginsTitle, messages.ja.menuInstalledPlugins], ['インストールされているプラグイン', 'プラグイン一覧'], 'source wording');
  same([registry.plugins.kind, registry.about.kind], ['action', 'action'], 'registry');
});

const rows = (titles: [string, string][]): PluginRow[] => titles.map(([title, version], i) =>
  ({ title, author: '', version, homepage: '', id: 'p' + i, set: 's', dependencies: [] }));
Deno.test('column sorting follows ListViewItemComparer: same column flips, another column ascends, ties keep load order', () => {
  same(initialPluginSort, { column: 'title', descending: false }, 'column 0 ascending at open');
  same(nextPluginSort(initialPluginSort, 'title'), { column: 'title', descending: true }, 'same column flips');
  same(nextPluginSort({ column: 'title', descending: true }, 'author'), { column: 'author', descending: false }, 'another column ascends');
  const list = rows([['b', ''], ['a', '1.0'], ['b', '2'], ['c', '']]);
  same(sortPlugins(list, { column: 'title', descending: false }, 'en').map(r => r.id), ['p1', 'p0', 'p2', 'p3'], 'ascending, stable');
  same(sortPlugins(list, { column: 'title', descending: true }, 'en').map(r => r.id), ['p3', 'p0', 'p2', 'p1'], 'descending, stable');
  same(sortPlugins(list, { column: 'version', descending: false }, 'en').map(r => r.version), ['', '', '1.0', '2'], 'empty versions first');
});

Deno.test('the bundled set lists its 54 selected plugins and the original car set with manifest homepage, version and dependencies; two are excluded', () => {
  const en = bundledPluginRows(catalog, 'en'), ja = bundledPluginRows(catalog, 'ja');
  same(en.map(r => r.id), catalog.pluginOrder, 'load order');
  // 54 pinned ExAV plugins plus the port-original road-car set (STRETCH-ROAD-CARS).
  same(en.length, 55, 'selected plugins');
  const by = (list: PluginRow[], id: string) => list.find(r => r.id === id) ?? fail('missing ' + id);
  same([by(ja, 'SpeedLimit').title, by(en, 'SpeedLimit').title], ['速度制限モジュール', 'Speed Limit Module'], 'title overlay');
  same([by(ja, 'online.freetrain.road.cars').title, by(en, 'online.freetrain.road.cars').title], ['自動車', 'Cars'], 'original plugin title');
  same(by(en, 'jp.sourceforge.freetrain-exav.plugin.tools.stationlist').version, '1.0.0.0', 'the only declared version');
  same(en.filter(r => r.version).length, 1, 'other versions empty, as Plugin.cs');
  same(by(ja, 'org.kohsuke.freetrain.road.dh').homepage, '通信圏外', 'homepage text as declared');
  same(by(ja, 'org.kohsuke.freetrain.music').author, '', 'root <author> only, never a contribution\'s');
  same(by(en, 'jp.co.tripod.chiname.lib.generic').dependencies, ['org.kohsuke.freetrain.structure.c477', 'system'], 'dependencies');
  same(by(en, 'system').dependencies, [], 'system has none');
  if (en.some(r => r.set !== bundledIdentity.id)) fail('set');
  same(excludedPlugins(catalog, 'ja').map(p => p.id), ['org.kohsuke.freetrain.music.a4mem', 'org.kohsuke.freetrain.tools.dbgwnd'], 'excluded');
  same(packPluginRows({ id: 'fixture-one' }, { plugins: [{ id: 'x', title: 'X', author: 'A', homepage: 'h', dependencies: ['system'] }] }),
    [{ title: 'X', author: 'A', version: '', homepage: 'h', id: 'x', set: 'fixture-one', dependencies: ['system'] }], 'optional rows');
});

const fixture = () => new Blob([read('web/tests/fixtures/city-v15.json')]);
const saved = async (edit: (s: Record<string, unknown>) => void) => {
  const s = JSON.parse(read('web/tests/fixtures/city-v15.json')); edit(s); return readSaveIdentity(new Blob([JSON.stringify(s)]));
};
Deno.test('a rejected save is explained from its head against the installed content, without importing it', async () => {
  const installed = installedPacks([]);
  const current = (await readSaveIdentity(fixture()))!;
  same([current.saveVersion, current.ruleset, current.contentVersion], [15, 'mixed-railway-1', 'mixed-railway-content-1'], 'head identity');
  same(diagnoseSave(current, installed, saveFormatVersion).verdict, 'contents', 'everything installed: the contents were rejected');
  const missing = (await saved(s => { (s.requiredPacks as unknown[]).push({ id: 'fixture-x', version: '3', catalogHash: 'a'.repeat(64) }); }))!;
  const m = diagnoseSave(missing, installed, saveFormatVersion);
  same([m.verdict, m.packs.map(p => p.status)], ['content', ['installed', 'missing']], 'missing pack');
  same(diagnoseSave(missing, installedPacks([{ id: 'fixture-x', version: '3', catalogHash: 'a'.repeat(64) }]), saveFormatVersion).verdict, 'contents', 'enabled optional pack');
  const other = (await saved(s => { (s.requiredPacks as { version: string }[])[0].version = '1'; }))!;
  same(diagnoseSave(other, installed, saveFormatVersion).packs[0], { pack: other.requiredPacks![0], status: 'otherVersion', installed: [bundledIdentity] }, 'other version');
  const changed = (await saved(s => { (s.requiredPacks as { catalogHash: string }[])[0].catalogHash = 'b'.repeat(64); }))!;
  same(diagnoseSave(changed, installed, saveFormatVersion).packs[0].status, 'otherCatalog', 'other catalog');
  const older = (await saved(s => { s.saveVersion = 12; }))!;
  same([diagnoseSave(older, installed, saveFormatVersion).format, diagnoseSave(older, installed, saveFormatVersion).verdict], ['older', 'format'], 'older');
  same(diagnoseSave((await saved(s => { s.saveVersion = 16; }))!, installed, saveFormatVersion).format, 'newer', 'newer');
  same(diagnoseSave((await saved(s => { s.ruleset = 'legacy-exav'; }))!, installed, saveFormatVersion).verdict, 'rules', 'rules');
  same(await readSaveIdentity(new Blob(['not a save'])), undefined, 'unreadable');
  // Only the head is read: a large tail is never parsed.
  const big = new Blob([read('web/tests/fixtures/city-v15.json').slice(0, 400), 'x'.repeat(1 << 20)]);
  same((await readSaveIdentity(big))!.requiredPacks, current.requiredPacks, 'head only');
});

Deno.test('About shows build, protocol, save format and content identity, and never a VRAM figure (P9-D006)', () => {
  const labels: AboutLabels = { build: 'Version', protocol: 'Protocol', saveFormat: 'Save format', worldRules: 'World rules', requiredContent: 'Requires',
    bundledContent: 'Bundled', optionalContent: 'Optional', contentSet: 'Set', none: 'None' };
  const identity = { app: 'FreeTrain Online', build: 'abc', protocol: 19, saveFormat: saveFormatVersion, ruleset: 'mixed-railway-1',
    contentVersion: 'mixed-railway-content-1', requiredPacks: [bundledIdentity], packs: [] };
  const lines = Object.fromEntries(aboutLines(identity, labels));
  same([lines.Version, lines.Protocol, lines['Save format'], lines['World rules'], lines.Optional, lines.Set],
    ['abc', '19', '15', 'mixed-railway-1 · mixed-railway-content-1', 'None', 'None'], 'identity lines');
  if (!lines.Requires.includes(bundledIdentity.catalogHash) || !lines.Bundled.includes('ExAV 2.1.1.12 @ 883cf7d')) fail('content identity');
  // The connect dialog has no world: only the build lines and the bundled content.
  same(aboutLines({ app: 'FreeTrain Online', build: 'abc', protocol: 19, saveFormat: saveFormatVersion }, labels).map(([k]) => k),
    ['Version', 'Protocol', 'Save format', 'Bundled'], 'connect dialog lines');
  const about = read('web/src/AboutDialog.svelte');
  if (/VRAM|deviceMemory|WEBGL_debug_renderer_info/.test(about)) fail('VRAM figure');
  same(saveFormatVersion, Number(read('src/FreeTrain.Online.Persistence/SaveCodec.cs').match(/public const int Version = (\d+);/)![1]), 'SaveCodec.Version');
});

Deno.test('attribution matches about.html, readme_ftexav.txt and the shipped notices (MAN-O15)', async () => {
  const html = read('content/bundled-v2/source/trunk/core/res/about.html');
  const fromHtml = [...html.matchAll(/FONT-SIZE: 10pt">\s*(\S+)\s*<\/div>\s*<div align="right">\s*&copy;Copyright by <a href="mailto:[^"]+">([^<]+)<\/a> et al,\s*(\d+)-\s*<\/div>\s*<div align="right">\s*<a href="([^"]+)">/g)]
    .map(m => ({ product: m[1], holder: m[2], since: Number(m[3]), url: m[4] }));
  same(lineage, fromHtml, 'About lineage');
  same(record.lineage, fromHtml, 'recorded lineage');
  // Each line's icon is about.html's GIF for it, served as PNG by scripts/about-icons.py; FreeTrain Online's is the port's own.
  same([...html.matchAll(/<img src="([^"]+)"/g)].map(m => m[1]), ['FTicon.gif', 'FTEXicon.gif', 'FTEXAVicon.gif'], 'about.html icons');
  same(lineage.map(l => lineageIcons[l.product]), ['/assets/about-freetrain.png', '/assets/about-freetrain-ex.png', '/assets/about-freetrain-exav.png'], 'lineage icons');
  for (const icon of [...Object.values(lineageIcons), portIcon]) Deno.statSync(new URL('web/public' + icon, root));
  const license = read('web/src/LicenseDialog.svelte'), readme = new TextDecoder('shift_jis').decode(Deno.readFileSync(new URL('content/bundled-v2/source/trunk/doc/readme_ftexav.txt', root)));
  // Each copyright line is shown once, in About's lineage; readme_ftexav.txt's holders and years are among them.
  const squash = (s: string) => s.replace(/[ -]/g, '').toLowerCase();
  for (const [year, holder] of [['2005', 'C477'], ['2008', 'FreeTrainEx-Aver Project']]) {
    if (!readme.includes(`Copyright (C) ${year} - , ${holder} et al.`)) fail('readme_ftexav.txt changed');
    if (!lineage.some(l => String(l.since) === year && squash(l.holder) === squash(holder))) fail('About lineage lost ' + holder);
  }
  same([...deadHomepages], [lineage[1].url, lineage[2].url], 'dead homepages are the two sourceforge.jp projects');
  if (/Copyright \(C\)|59 Temple Place/.test(read('web/src/AboutDialog.svelte') + license)) fail('duplicated notice');
  same(portLineage.url, 'https://github.com/FreeTrain-Online/freetrain', 'project URL');
  // The bundled notices are served byte-identical and License embeds the COPYING.txt the catalog names.
  for (const notice of catalog.notices) {
    const bytes = Deno.readFileSync(new URL('web/public' + notice.url, root));
    same(await sha256(bytes), notice.sha256, notice.path);
  }
  const copying = catalog.notices.find(n => n.path === 'trunk/doc/COPYING.txt')!;
  if (!license.includes("content/bundled-v2/source/trunk/doc/COPYING.txt?raw")) fail('License text source');
  same(await sha256(Deno.readFileSync(new URL('content/bundled-v2/source/trunk/doc/COPYING.txt', root))), copying.sha256, 'COPYING.txt');
  for (const entry of Deno.readDirSync(new URL('doc/notices/', root)))
    if (entry.isDirectory && !license.includes(`doc/notices/${entry.name}/`)) fail('Third-party notice not in License: ' + entry.name);
  const credits = read('web/src/CreditsDialog.svelte');
  // Credits names the author in both languages. The browser test checks the homepage in About's lineage.
  if (!credits.includes('{text.originalAuthorName}')) fail('Original author in Credits');
  same([messages.en.originalAuthorName, messages.ja.originalAuthorName], [lineage[0].holder, '川口耕介'], 'Original author names');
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
