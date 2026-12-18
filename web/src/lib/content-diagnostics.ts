// P9-13: installed content, About and save-content diagnostics (PluginListDialog, AboutDialog,
// MAN-A21/O10/O15, P9-D006). Pure data helpers; the dialogs render them.
import manifests from '../generated/plugin-manifests.json' with { type: 'json' };
import canonical from '../../../prototype/protocol/canonical-profile.json' with { type: 'json' };
import prototype from '../../../prototype/protocol/prototype-profile.json' with { type: 'json' };
import terrain from '../generated/terrain-profile.json' with { type: 'json' };
import railway from '../generated/railway-profile.json' with { type: 'json' };
import { pluginText } from './plugin-localization.ts';
import { sha256 } from './content-recipes.ts';
import type { RenderCatalog } from './content-recipes.ts';
import type { PluginPack } from './optional-content.ts';

export interface Pack { id: string; version: string; catalogHash: string }

// ---- Installed plugins (PluginListDialog) -------------------------------------------------
// ExAV's columns: 名前, 製作者, Ver., 連絡先, プラグイン名, プラグインディレクトリ. The directory becomes
// the content set holding the plugin (P9-13-A01), and the declared dependencies are added.
export const pluginColumns = ['title', 'author', 'version', 'homepage', 'id', 'set', 'dependencies'] as const;
export type PluginColumn = typeof pluginColumns[number];
export interface PluginRow { title: string; author: string; version: string; homepage: string; id: string; set: string; dependencies: readonly string[] }
export interface PluginSort { column: PluginColumn; descending: boolean }
// The constructor installs ListViewItemComparer at column 0, ascending.
export const initialPluginSort: PluginSort = { column: 'title', descending: false };
// ListViewItemComparer.columnNo: the same column again flips the order; another column sorts ascending.
export const nextPluginSort = (sort: PluginSort, column: PluginColumn): PluginSort =>
  sort.column === column ? { column, descending: !sort.descending } : { column, descending: false };
const cell = (row: PluginRow, column: PluginColumn) => column === 'dependencies' ? row.dependencies.join(', ') : row[column];
/** String.Compare on the shown text, as the source comparer does; ties keep the load order (stable sort). */
export function sortPlugins(rows: readonly PluginRow[], sort: PluginSort, locale: string): PluginRow[] {
  const collator = new Intl.Collator(locale);
  const sign = sort.descending ? -1 : 1;
  return [...rows].sort((a, b) => sign * collator.compare(cell(a, sort.column), cell(b, sort.column)));
}

interface CatalogPlugin { id: string; title?: string; author: unknown; dependencies?: readonly string[]; homepage?: string }
export interface BundledCatalogPlugins { packId: string; version: string; source: { revision: string }; plugins?: CatalogPlugin[]; pluginOrder?: string[];
  localizations?: RenderCatalog['localizations'];
  notices?: { path: string; url: string; sha256: string }[] }
const manifestOf = new Map(manifests.plugins.map(p => [p.id, p]));
export const bundledManifests = manifests;

/** The bundled set's selected plugins in load order, with localized title and author (P2 overlay). */
export function bundledPluginRows(catalog: BundledCatalogPlugins, locale: string): PluginRow[] {
  if (catalog.packId !== manifests.packId || catalog.source.revision !== manifests.sourceRevision) throw new Error('Plugin metadata belongs to another catalog');
  const order = catalog.pluginOrder ?? catalog.plugins?.map(p => p.id) ?? [];
  return order.map(id => {
    const plugin = catalog.plugins?.find(p => p.id === id), manifest = manifestOf.get(id);
    if (!plugin || !manifest) throw new Error('Unknown bundled plugin ' + id);
    return { title: pluginText(catalog, plugin, 'title', locale) ?? '', author: pluginText(catalog, plugin, 'author', locale) ?? '',
      version: manifest.version, homepage: manifest.homepage, id, set: catalog.packId, dependencies: plugin.dependencies ?? [] };
  });
}
/** Source plugins the owner left out of the bundled set (their manifests stay source evidence). */
export function excludedPlugins(catalog: BundledCatalogPlugins, locale: string) {
  return manifests.excluded.map(p => ({ id: p.id, title: pluginText(catalog, p, 'title', locale) ?? p.title }));
}
/** An optional pack's plugins from its verified catalog. Its text is shown as declared (no overlay). */
export function packPluginRows(pack: Pick<PluginPack, 'id'>, catalog: { plugins?: CatalogPlugin[]; pluginOrder?: string[] }): PluginRow[] {
  const order = catalog.pluginOrder ?? catalog.plugins?.map(p => p.id) ?? [];
  return order.map(id => {
    const plugin = catalog.plugins?.find(p => p.id === id);
    if (!plugin) throw new Error('Unknown pack plugin ' + id);
    return { title: plugin.title ?? '', author: typeof plugin.author === 'string' ? plugin.author : '', version: '',
      homepage: plugin.homepage ?? '', id, set: pack.id, dependencies: plugin.dependencies ?? [] };
  });
}
/** Fetch an enabled pack's catalog again and check it against the hash the server pinned. */
export async function loadPackCatalog(pack: Pick<PluginPack, 'catalogUrl' | 'catalogHash'>, signal?: AbortSignal) {
  const response = await fetch(pack.catalogUrl, { signal, credentials: 'same-origin', cache: 'no-store' });
  if (!response.ok) throw new Error('Pack catalog unavailable');
  const bytes = new Uint8Array(await response.arrayBuffer());
  if (await sha256(bytes) !== pack.catalogHash) throw new Error('Pack catalog hash mismatch');
  return JSON.parse(new TextDecoder().decode(bytes)) as { plugins?: CatalogPlugin[]; pluginOrder?: string[] };
}

// ---- About (AboutDialog, P9-D006) -----------------------------------------------------------
// about.html's three copyright lines, with their homepages. The mailto links are not kept (P9-13-A05).
export const lineage = [
  { product: 'FreeTrain', holder: 'Kohsuke Kawaguchi', since: 2002, url: 'http://www.kohsuke.org/freetrain/' },
  { product: 'FreeTrainEx', holder: 'C477', since: 2005, url: 'http://sourceforge.jp/projects/freetrain/' },
  { product: 'FreeTrainEx-Av', holder: 'FreeTrainEx Aver Project', since: 2008, url: 'http://sourceforge.jp/projects/freetrain-exav/' },
] as const;
// Adapted: about.html's sourceforge.jp homepages for FreeTrainEx and FreeTrainEx-Av no longer resolve, so About shows
// them as plain text, not links. The lineage above keeps them as recorded in about.html.
export const deadHomepages: ReadonlySet<string> = new Set(['http://sourceforge.jp/projects/freetrain/', 'http://sourceforge.jp/projects/freetrain-exav/']);
export const portLineage = { holder: 'Daniel Markstedt', since: 2026, url: 'https://github.com/FreeTrain-Online/freetrain' } as const;
// about.html floats FTicon.gif, FTEXicon.gif and FTEXAVicon.gif beside the three lines; scripts/about-icons.py serves
// them as PNG. FreeTrain Online's line carries the port's own icon.
export const lineageIcons: Readonly<Record<(typeof lineage)[number]['product'], string>> = {
  FreeTrain: '/assets/about-freetrain.png', FreeTrainEx: '/assets/about-freetrain-ex.png', 'FreeTrainEx-Av': '/assets/about-freetrain-exav.png' };
export const portIcon = '/assets/about-freetrain-ol.png';
export const bundledIdentity: Pack = terrain.requiredPacks[0];
export interface AboutIdentity {
  app: string; build: string; protocol: number; saveFormat: number;
  ruleset?: string; contentVersion?: string; requiredPacks?: readonly Pack[];
  // Without packs (the connect dialog, before any world), About shows only the build and bundled content lines.
  contentSet?: string; packs?: readonly Pick<PluginPack, 'id' | 'version' | 'catalogHash'>[];
}
export interface AboutLabels { build: string; protocol: string; saveFormat: string; worldRules: string; requiredContent: string; bundledContent: string; optionalContent: string; contentSet: string; none: string }
const packLine = (p: Pack) => `${p.id} ${p.version} (${p.catalogHash})`;
/** About's identity lines: build, protocol, save format and catalog identity. */
export function aboutLines(identity: AboutIdentity, labels: AboutLabels): [string, string][] {
  const bundled: [string, string] = [labels.bundledContent, `${packLine(bundledIdentity)} · ExAV ${manifests.engineVersion} @ ${manifests.sourceRevision.slice(0, 7)}`];
  const build: [string, string][] = [[labels.build, identity.build], [labels.protocol, String(identity.protocol)], [labels.saveFormat, String(identity.saveFormat)]];
  if (!identity.packs) return [...build, bundled];
  return [
    ...build,
    [labels.worldRules, identity.ruleset ? `${identity.ruleset} · ${identity.contentVersion}` : labels.none],
    [labels.requiredContent, identity.requiredPacks?.length ? identity.requiredPacks.map(packLine).join(', ') : labels.none],
    bundled,
    [labels.optionalContent, identity.packs.length ? identity.packs.map(packLine).join(', ') : labels.none],
    [labels.contentSet, identity.contentSet ?? labels.none],
  ];
}

// ---- Save content diagnosis (MAN-A21, MAN-O10) --------------------------------------------------
// A rejected upload names what it needs; the browser explains it against what this server has.
// Nothing is imported or converted and the current world is unchanged.
export interface SaveIdentity { saveVersion?: number; ruleset?: string; contentVersion?: string; requiredPacks?: Pack[] }
const HEAD_BYTES = 64 * 1024;
const validPack = (p: unknown): p is Pack => !!p && typeof p === 'object' && ['id', 'version', 'catalogHash'].every(k => typeof (p as Record<string, unknown>)[k] === 'string');
/** Saves start with saveVersion, ruleset, contentVersion and requiredPacks (SaveCodec.Document), so the
 * file's head is enough; a file whose head names none of them is not diagnosed. */
export async function readSaveIdentity(file: Blob): Promise<SaveIdentity | undefined> {
  const head = await file.slice(0, HEAD_BYTES).text();
  const scalar = (key: string, pattern: string) => head.match(new RegExp(`"${key}"\\s*:\\s*(${pattern})`))?.[1];
  const version = scalar('saveVersion', '\\d{1,9}'), text = (key: string) => {
    const raw = scalar(key, '"(?:[^"\\\\]|\\\\.){0,200}"');
    try { return raw === undefined ? undefined : JSON.parse(raw) as string; } catch { return undefined; }
  };
  let requiredPacks: Pack[] | undefined;
  const start = head.search(/"requiredPacks"\s*:\s*\[/);
  if (start >= 0) {
    const open = head.indexOf('[', start), close = head.indexOf(']', open);
    try {
      const packs: unknown = close > open ? JSON.parse(head.slice(open, close + 1)) : undefined;
      if (Array.isArray(packs) && packs.length <= 64 && packs.every(validPack)) requiredPacks = packs.map(({ id, version, catalogHash }) => ({ id, version, catalogHash }));
    } catch { /* not a readable list */ }
  }
  const identity: SaveIdentity = { saveVersion: version === undefined ? undefined : Number(version), ruleset: text('ruleset'), contentVersion: text('contentVersion'), requiredPacks };
  return Object.values(identity).some(v => v !== undefined) ? identity : undefined;
}
// The world rules and packs a server of this build accepts: the four profiles and the enabled optional packs.
export const supportedProfiles = [canonical, prototype, terrain, railway].map(p => ({ ruleset: p.ruleset, contentVersion: p.contentVersion, requiredPacks: p.requiredPacks as Pack[] }));
export function installedPacks(enabled: readonly Pick<PluginPack, 'id' | 'version' | 'catalogHash'>[]): Pack[] {
  const all = [...supportedProfiles.flatMap(p => p.requiredPacks), ...enabled.map(({ id, version, catalogHash }) => ({ id, version, catalogHash }))];
  return all.filter((p, i) => all.findIndex(q => q.id === p.id && q.version === p.version && q.catalogHash === p.catalogHash) === i);
}
export type PackStatus = 'installed' | 'otherVersion' | 'otherCatalog' | 'missing';
export interface SaveDiagnosis {
  format: 'current' | 'older' | 'newer' | 'unknown';
  rules: 'supported' | 'unsupported' | 'unknown';
  packs: { pack: Pack; status: PackStatus; installed: readonly Pack[] }[];
  verdict: 'format' | 'rules' | 'content' | 'contents';
}
export function diagnoseSave(identity: SaveIdentity, installed: readonly Pack[], saveFormat: number): SaveDiagnosis {
  const format = identity.saveVersion === undefined ? 'unknown' : identity.saveVersion < saveFormat ? 'older' : identity.saveVersion > saveFormat ? 'newer' : 'current';
  const rules = identity.ruleset === undefined ? 'unknown'
    : supportedProfiles.some(p => p.ruleset === identity.ruleset && p.contentVersion === identity.contentVersion) ? 'supported' : 'unsupported';
  const packs = (identity.requiredPacks ?? []).map(pack => {
    const same = installed.filter(p => p.id === pack.id);
    const status: PackStatus = same.some(p => p.version === pack.version && p.catalogHash === pack.catalogHash) ? 'installed'
      : !same.length ? 'missing' : same.some(p => p.version === pack.version) ? 'otherCatalog' : 'otherVersion';
    return { pack, status, installed: same };
  });
  const verdict = format === 'older' || format === 'newer' ? 'format' : rules === 'unsupported' ? 'rules'
    : packs.some(p => p.status !== 'installed') ? 'content' : 'contents';
  return { format, rules, packs, verdict };
}
