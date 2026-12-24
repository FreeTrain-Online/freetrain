import { locales } from '../src/lib/localization.ts';
import { canonicalLocale } from '../src/lib/locale-matching.ts';
import { bundledProfiles, getCachedPointer } from '../src/lib/content-profiles.ts';
import marketEnglish from '../../content/localization/fto-bundled/stock-market-en.json' with { type: 'json' };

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

export async function checkLocales() {
  const pointer = getCachedPointer();
  if (!pointer) throw new Error('Prepared content cache not found. Run deno task import:content (or freetrain-plugins prepare) first.');

  const stockCatalog = bundledProfiles.stockCatalog;
  const stockMarket = bundledProfiles.stockMarket;
  const japaneseScript = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u;

  for (const stock of stockCatalog) {
    for (const field of ['company', 'type', 'name', 'author', 'description'] as const) {
      const enVal = stock[field];
      const jaVal = stock[`${field}Ja`];
      if (!enVal || !enVal.trim()) throw new Error(`Missing English stock field: ${stock.id}/${field}`);
      if (japaneseScript.test(enVal)) throw new Error(`Japanese text leaked into English stock field: ${stock.id}/${field}`);
      if (!jaVal || !jaVal.trim()) throw new Error(`Missing Japanese stock field: ${stock.id}/${field}`);
    }
  }

  // P8-13: every stock market name/message is classified against its exact source text.
  const marketEntries = marketEnglish.entries as Record<string, { original: string; text: string | null; status: string }>;
  const marketTexts: [string, string][] = [
    ...stockMarket.businessTypes.map(t => [`business/${t.id}/name`, t.name] as [string, string]),
    ...stockMarket.companies.map(c => [`company/${c.id}/name`, c.name] as [string, string]),
    ...stockMarket.events.flatMap(e => e.descriptions.map(d => [d.key, d.text] as [string, string])),
  ];
  if (Object.keys(marketEntries).filter(k => /^(business|company|event)\//.test(k)).length !== marketTexts.length) {
    throw new Error('Stock market text coverage changed');
  }
  for (const [key, original] of marketTexts) {
    const e = marketEntries[key];
    if (e?.original !== original || typeof e.text !== 'string' || !e.text.trim()) throw new Error(`Stale stock market text: ${key}`);
    if (e.status === 'retained-source-name' ? e.text !== original : /[\u3040-\u30ff\u3400-\u9fff]/.test(e.text)) {
      throw new Error(`Unreviewed stock market text: ${key}`);
    }
  }

  const source = locales.en;
  for (const [id, locale] of Object.entries(locales)) {
    if (canonicalLocale(id) !== id || !locale.label.trim() || !['ltr', 'rtl'].includes(locale.direction)) throw new Error(`Invalid locale: ${id}`);
    validateMessages(source.messages, locale.messages, `${id}/app`);
    validateMessages(source.gallery, locale.gallery, `${id}/gallery`);
    validateMessages({ gameTime: source.formats.gameTime }, { gameTime: locale.formats.gameTime }, `${id}/formats`);
    if (locale.formats.weekdays.length !== 7 || locale.formats.weekdays.some(day => !day.trim())) throw new Error(`${id}: seven weekdays required`);
    for (const [form, wording] of Object.entries(locale.formats.frameCount)) {
      if (!['zero', 'one', 'two', 'few', 'many', 'other'].includes(form) || !wording.trim() || parameters(wording).join() !== 'count') throw new Error(`${id}: invalid plural form`);
    }
    if (!locale.formats.frameCount.other) throw new Error(`${id}: plural fallback required`);
  }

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
  const { entries: reviewed }: { entries: Record<string, { originalText: string; localizedText?: string; replacedBy?: string }> } =
    JSON.parse(await Deno.readTextFile(new URL('../../content/localization/fto-bundled/source.json', import.meta.url)));
  const delivered = new Set<string>();
  const localized = new Set<string>();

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
        if (id === 'ja' && contributionId) {
          const identity = `${plugin.id}/${key}`;
          if (contributionField(contrib, field) !== undefined) localized.add(identity);
          if (reviewed[identity]) {
            const review = reviewed[identity];
            if ((review.localizedText ?? review.originalText) !== entry.text) {
              throw new Error(`Source review text mismatch for ${identity}`);
            }
            delivered.add(identity);
          }
        }
      }
    }
  }

  for (const [identity, { replacedBy }] of Object.entries(reviewed)) {
    const pluginId = identity.slice(0, identity.indexOf('/'));
    if (!preparedById.has(pluginId)) continue; // excluded plugin
    if (!delivered.has(identity) && !(replacedBy && localized.has(replacedBy)))
      throw new Error(`Missing reviewed localization entry: ${identity}`);
  }
  console.log(`Localization checks passed: ${Object.keys(locales).length} UI locales, ${glossary.terms.length} glossary terms, ${delivered.size} reviewed content strings, ${Object.keys(blocks).length} localized plugins`);
}
if (import.meta.main) await checkLocales();
