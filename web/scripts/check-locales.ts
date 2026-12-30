import { locales, type LocaleDefinition } from '../src/lib/localization.ts';
import { canonicalLocale } from '../src/lib/locale-matching.ts';
import { stockText } from '../src/lib/stock-catalog.ts';
import { opponentCount } from '../src/lib/stadium-properties.ts';
import { manual } from '../manual/src/content.ts';
import { manualChapters, manualLanguages } from '../manual/src/languages.ts';
import type { ManualText } from '../manual/src/types.ts';
import { bundledProfiles, getCachedPointer } from '../src/lib/content-profiles.ts';

export function parameters(text: string): string[] {
  return [...new Set([...text.matchAll(/\{([a-zA-Z][a-zA-Z0-9]*)\}/g)].map(m => m[1]))].sort();
}
export function validateMessages(source: Record<string, string>, translated: Record<string, string>, label: string): void {
  if (JSON.stringify(Object.keys(source).sort()) !== JSON.stringify(Object.keys(translated).sort())) throw new Error(`${label}: missing or unknown keys`);
  for (const [key, value] of Object.entries(translated)) {
    if (typeof value !== 'string' || !value.trim()) throw new Error(`${label}.${key}: empty message`);
    if (JSON.stringify(parameters(value)) !== JSON.stringify(parameters(source[key]))) throw new Error(`${label}.${key}: interpolation parameters differ`);
  }
}
const reports = async (id: string): Promise<Record<string, string>> =>
  JSON.parse(await Deno.readTextFile(new URL(`../src/locales/${id}/reports.json`, import.meta.url)));
/** A translated directory that is not registered would never be shown, and nothing else would report it. */
async function requireDirectories(root: URL, expected: string[]) {
  const found: string[] = [];
  for await (const entry of Deno.readDir(root)) if (entry.isDirectory) found.push(entry.name);
  if (found.sort().join() !== [...expected].sort().join()) throw new Error(`${root.pathname}: directories ${found.join(', ')}, registered languages ${expected.join(', ')}`);
}
export function validateFormats(id: string, formats: LocaleDefinition['formats']): void {
  const source = locales.en.formats;
  if (JSON.stringify(Object.keys(source).sort()) !== JSON.stringify(Object.keys(formats).sort())) throw new Error(`${id}/formats: missing or unknown keys`);
  validateMessages({ gameTime: source.gameTime, monthDay: source.monthDay }, { gameTime: formats.gameTime, monthDay: formats.monthDay }, `${id}/formats`);
  // The clock takes {time}, or {hour} and {minute} with the language's own wording.
  if (!['day,month,time,weekday,year', 'day,hour,minute,month,weekday,year'].includes(parameters(formats.statusClock).join())) throw new Error(`${id}/formats.statusClock: interpolation parameters differ`);
  if (formats.weekdays.length !== 7 || formats.weekdays.some(day => !day.trim())) throw new Error(`${id}: seven weekdays required`);
  if (JSON.stringify(Object.keys(source.counts).sort()) !== JSON.stringify(Object.keys(formats.counts).sort())) throw new Error(`${id}/formats.counts: missing or unknown keys`);
  const categories = new Intl.PluralRules(id).resolvedOptions().pluralCategories;
  for (const [phrase, forms] of Object.entries(formats.counts)) {
    for (const [form, wording] of Object.entries(forms)) {
      if (!(categories as string[]).includes(form) || !wording.trim() || parameters(wording).join() !== 'count') throw new Error(`${id}: invalid plural form ${phrase}.${form}`);
    }
    if (!forms.other) throw new Error(`${id}: plural fallback required: ${phrase}`);
  }
}
/** Every manual language has the same chapters, sections, links and pictures as English. */
export function manualOutline(text: ManualText): string {
  return JSON.stringify([Object.keys(text.labels).sort(), text.chapters.map(c => [c.id, c.sections.map(s =>
    [s.id, s.links ?? [], s.external?.href ?? '', s.screenshot?.file ?? '', (s.parts ?? []).map(p => p.screenshot?.file ?? '')])])]);
}
async function checkManual() {
  const web = new URL('../manual/', import.meta.url);
  for (const [id, { label }] of Object.entries(manualLanguages)) {
    if (!(id in locales) || canonicalLocale(id) !== id || !label.trim()) throw new Error(`manual/${id}: not a game language`);
    const text = manual[id as keyof typeof manualLanguages];
    if (manualOutline(text) !== manualOutline(manual.en)) throw new Error(`manual/${id}: chapters, sections, links or labels differ from English`);
    if (text.chapters.map(c => c.id).join() !== manualChapters.join()) throw new Error(`manual/${id}: chapter pages differ`);
    if (parameters(text.labels.chapterNumber).join() !== 'number') throw new Error(`manual/${id}: chapterNumber needs {number}`);
    const empty = (value: unknown): boolean => typeof value === 'string' ? !value.trim() : value !== null && typeof value === 'object' && Object.values(value).some(empty);
    if (empty(text.labels) || empty(text.chapters) || !text.attribution.trim()) throw new Error(`manual/${id}: empty text`);
    for (const chapter of manualChapters) {
      if (!(await Deno.readTextFile(new URL(`${id}/${chapter}.html`, web))).includes(`<html lang="${id}">`)) throw new Error(`manual/${id}/${chapter}.html: wrong page language`);
    }
  }
}
export interface GlossaryTerm { id: string; ja: string; enForms: string[]; exact?: boolean; keys: string[]; source: string; decision: string }
export function validateGlossary(terms: GlossaryTerm[], en: Record<string, string>, ja: Record<string, string>): void {
  const ids = new Set<string>();
  for (const term of terms) {
    if (ids.has(term.id) || !term.ja.trim() || !term.enForms.length || !term.source.trim() || !term.decision.trim()) throw new Error(`Invalid glossary term: ${term.id}`);
    ids.add(term.id);
    const forms = term.enForms.map(f => f.toLowerCase());
    for (const key of term.keys) {
      if (!(key in en) || !(key in ja)) throw new Error(`Glossary ${term.id}: unknown key ${key}`);
      if (!ja[key].includes(term.ja)) throw new Error(`Glossary ${term.id}: ${key} Japanese lacks ${term.ja}`);
      if (!forms.some(f => en[key].toLowerCase().includes(f))) throw new Error(`Glossary ${term.id}: ${key} English lacks ${term.enForms.join(' / ')}`);
    }
    if (term.exact) {
      const labels = Object.keys(ja).filter(k => ja[k] === term.ja);
      if (!labels.length && !term.keys.length) throw new Error(`Glossary ${term.id}: binds nothing`);
      for (const key of labels) if (!term.enForms.includes(en[key])) throw new Error(`Glossary ${term.id}: ${key} reads "${en[key]}", not ${term.enForms.join(' / ')}`);
    } else if (!term.keys.length) throw new Error(`Glossary ${term.id}: binds nothing`);
  }
}

/** The keys of names.json: everything in the prepared stock market and every stadium opponent that has a name. */
export function nameKeys(): string[] {
  const { businessTypes, companies, events } = bundledProfiles.stockMarket;
  return [
    ...businessTypes.map(t => `business/${t.id}/name`), ...companies.map(c => `company/${c.id}/name`),
    ...events.flatMap(e => e.news),
    // The words that join the names in a news line, with their spaces.
    'literal/economy-name', 'literal/target-and', 'literal/target-others',
    ...Array.from({ length: opponentCount }, (_, i) => `opponent/${i}`),
  ];
}

export async function checkLocales(list = false) {
  const pointer = getCachedPointer();
  if (!pointer) throw new Error('Prepared content cache not found. Run deno task import:content (or freetrain-plugins prepare) first.');

  const stockCatalog = bundledProfiles.stockCatalog;
  const japaneseScript = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u;

  for (const stock of stockCatalog) {
    for (const field of ['company', 'type', 'name', 'author', 'description'] as const) {
      const enVal = stock[field];
      const jaVal = stockText(stock, field, 'ja');
      if (!enVal || !enVal.trim()) throw new Error(`Missing English stock field: ${stock.id}/${field}`);
      if (japaneseScript.test(enVal)) throw new Error(`Japanese text leaked into English stock field: ${stock.id}/${field}`);
      if (!jaVal || !jaVal.trim()) throw new Error(`Missing Japanese stock field: ${stock.id}/${field}`);
    }
  }

  const registered = Object.entries(locales) as [string, LocaleDefinition][];
  await requireDirectories(new URL('../src/locales/', import.meta.url), Object.keys(locales));
  const source = locales.en, sourceReports = await reports('en'), names: Record<string, string> = source.names;
  const unnamed = nameKeys().filter(key => !names[key]), unused = Object.keys(names).filter(key => !nameKeys().includes(key));
  if (unnamed.length || unused.length) throw new Error(`en/names: missing ${unnamed.join(', ') || 'none'}, unknown ${unused.join(', ') || 'none'}`);
  for (const [key, text] of Object.entries(names)) if (japaneseScript.test(text)) throw new Error(`en/names.${key}: Japanese text`);
  for (const [id, locale] of registered) {
    if (canonicalLocale(id) !== id || !locale.label.trim() || !['ltr', 'rtl'].includes(locale.direction)) throw new Error(`Invalid locale: ${id}`);
    validateMessages(source.messages, locale.messages, `${id}/app`);
    validateMessages(source.gallery, locale.gallery, `${id}/gallery`);
    const localeReports = await reports(id);
    validateMessages(sourceReports, localeReports, `${id}/reports`);
    validateFormats(id, locale.formats);
    validateMessages(names, locale.names, `${id}/names`);
    // Market news puts the names it is about here.
    for (const [key, text] of Object.entries(locale.names)) if (text.split('%target%').length !== names[key].split('%target%').length) throw new Error(`${id}/names.${key}: %target% differs`);
    if (id !== 'ja') for (const [file, texts] of Object.entries({ app: locale.messages, gallery: locale.gallery, reports: localeReports, names: locale.names }))
      for (const [key, text] of Object.entries(texts)) if (/[\p{Script=Hiragana}\p{Script=Katakana}]/u.test(text)) throw new Error(`${id}/${file}.${key}: Japanese text`);
  }
  await checkManual();

  const glossary = JSON.parse(await Deno.readTextFile(new URL('../src/locales/glossary.json', import.meta.url)));
  validateGlossary(glossary.terms, locales.en.messages as Record<string, string>, locales.ja.messages as Record<string, string>);

  const prepared = JSON.parse(await Deno.readTextFile(pointer.catalogPath));
  const preparedPlugins = prepared.plugins as { id: string; title: string; author: string; description?: string; path: string }[];
  const blocks = prepared.localizations as Record<string, {
    packId: string; sourceRevision: string; sourceLocale: string;
    locales: Record<string, Record<string, { source: string; text: string }>>;
  }>;
  const preparedById = new Map(preparedPlugins.map(plugin => [plugin.id, plugin]));
  const contributions = prepared.contributions as Record<string, unknown>[];

  function contributionField(c: Record<string, unknown> | undefined, field: string): string | undefined {
    if (!c) return undefined;
    if (field === 'type' && typeof c.trainType === 'string') return c.trainType;
    if (typeof c[field] === 'string') return c[field] as string;
    return undefined;
  }

  for (const plugin of preparedPlugins) {
    const block = blocks[plugin.id];
    if (!block) throw new Error(`Missing localization block for plugin: ${plugin.id}`);
    if (block.sourceLocale !== 'en' || !block.locales.ja) {
      throw new Error(`Invalid plugin locales: ${plugin.id}`);
    }
    if (japaneseScript.test(plugin.title) || japaneseScript.test(plugin.author)) {
      throw new Error(`Japanese text in English plugin header: ${plugin.id}`);
    }
    for (const [id, entries] of Object.entries(block.locales)) {
      if (canonicalLocale(id) !== id) throw new Error(`Invalid content locale: ${id}`);
      for (const [key, entry] of Object.entries(entries)) {
        const [contributionId, field] = key.includes('/') ? [key.slice(0, key.lastIndexOf('/')), key.slice(key.lastIndexOf('/') + 1)] : ['', key];
        const contrib = contributionId ? contributions.find(item => item.pluginId === plugin.id && item.id === contributionId) : undefined;
        const original = contributionId
          ? (contributionField(contrib, field) ?? entry.source)
          : ((preparedById.get(plugin.id)?.[field as 'title' | 'author' | 'description']) ?? entry.source);
        if (typeof original !== 'string' || entry.source !== original || !entry.text.trim() ||
          JSON.stringify(parameters(entry.text)) !== JSON.stringify(parameters(original))) {
          throw new Error(`Stale embedded translation: ${plugin.id}/${id}/${key}`);
        }
        if (id === 'ja' && japaneseScript.test(entry.source)) {
          throw new Error(`Japanese script in English source text: ${plugin.id}/${key}`);
        }
      }
    }
  }

  // Content that a language does not translate: a text that another language has, or a name that none has. Players
  // then see the English name, so this is reported, not refused. Authors are proper names; plugins may leave them out.
  for (const id of Object.keys(locales).filter(id => id !== 'en')) {
    const missing = Object.entries(blocks).flatMap(([plugin, { locales: languages }]) => {
      const own = languages[id] ?? {}, texts = new Map<string, string>();
      for (const entries of Object.values(languages)) for (const [key, { source }] of Object.entries(entries)) texts.set(key, source);
      // A building shows its group or its name, and a variant generated from one shows its parent's. NULL is the
      // built-in color library without colors, which players don't see.
      for (const c of contributions.filter(c => c.pluginId === plugin && !c.generatedFrom && c.name !== 'NULL')) {
        const named = ['group', 'name'].filter(field => contributionField(c, field)?.trim());
        if (named.length && !named.some(field => texts.has(`${c.id}/${field}`))) texts.set(`${c.id}/${named[0]}`, contributionField(c, named[0])!);
      }
      return [...texts].filter(([key]) => !/(^|\/)author$/.test(key) && !own[key]).map(([key, english]) => `${plugin}/${key}: ${english}`);
    });
    for (const node of bundledProfiles.categoryTree) if (!node.names[id]) missing.push(`CategoryTree.xml/${node.id}: ${node.names.en}`);
    // Text still reading as in English is not started, or is the same word in both languages.
    const { messages, gallery, names: translated } = locales[id as keyof typeof locales] as LocaleDefinition;
    const texts = { app: [source.messages, messages], gallery: [source.gallery, gallery], reports: [sourceReports, await reports(id)], names: [names, translated] } as
      Record<string, [Record<string, string>, Record<string, string>]>;
    const same = Object.entries(texts).flatMap(([file, [english, own]]) => Object.keys(english)
      .filter(key => own[key] === english[key] && /\p{L}/u.test(english[key].replace(/\{[^}]*\}/g, ''))).map(key => `${file}.${key}: ${english[key]}`));
    if (same.length) console.log(`${id}: ${same.length} texts read the same as in English${list ? `:\n${same.join('\n')}` : ' (check:locales --missing lists them)'}`);
    if (missing.length) console.log(`${id}: ${missing.length} content names are not translated${list ? `:\n${missing.join('\n')}` : ` (check:locales --missing lists them)`}`);
  }
  console.log(`Localization checks passed: ${Object.keys(locales).length} UI locales, ${Object.keys(manualLanguages).length} manual languages, ${glossary.terms.length} glossary terms, ${Object.keys(names).length} names, ${Object.keys(blocks).length} localized plugins`);
}
if (import.meta.main) await checkLocales(Deno.args.includes('--missing'));
