import { locales } from '../src/lib/localization.ts';
import { canonicalLocale } from '../src/lib/locale-matching.ts';
import { bundledLocalization } from '../src/lib/content-localization.ts';
import { sha256 } from '../src/lib/content-recipes.ts';
import stockCatalog from '../src/generated/stock-catalog.json' with {type:'json'};
import stockEnglish from '../../content/localization/exav-stable-bundled/stock-en.json' with {type:'json'};
import { bundledPluginLocalization } from '../src/lib/plugin-localization.ts';
import stockMarket from '../src/generated/stock-market.json' with {type:'json'};
import marketEnglish from '../../content/localization/exav-stable-bundled/stock-market-en.json' with {type:'json'};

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
// P9-15: the EN/JA glossary. Each term's keys carry it in both languages; an exact term also fixes the
// English of every message whose Japanese is exactly that term, so a label cannot drift in one panel.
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
  const stockEntries=stockEnglish.entries as Record<string,{original:string;text:string}>;
  if(Object.keys(stockEntries).length!==stockCatalog.length*5)throw new Error('Stock translation coverage changed');
  for(const stock of stockCatalog)for(const field of ['company','type','name','author','description'] as const){
    const e=stockEntries[`${stock.id}/${field}`];
    if(stock.binding.catalogHash!==stockEnglish.catalogHash||!e?.text.trim()||e.original!==stock[field])throw new Error(`Stale stock translation: ${stock.id}/${field}`);
  }
  // P8-13: every stock market name/message is classified against its exact source text.
  const marketEntries=marketEnglish.entries as Record<string,{original:string;text:string|null;status:string}>;
  const marketTexts:[string,string][]=[...stockMarket.businessTypes.map(t=>[`business/${t.id}/name`,t.name] as [string,string]),
    ...stockMarket.companies.map(c=>[`company/${c.id}/name`,c.name] as [string,string]),
    ...stockMarket.events.flatMap(e=>e.descriptions.map(d=>[d.key,d.text] as [string,string]))];
  if(Object.keys(marketEntries).filter(k=>/^(business|company|event)\//.test(k)).length!==marketTexts.length)throw new Error('Stock market text coverage changed');
  for(const [key,original] of marketTexts){
    const e=marketEntries[key];
    if(e?.original!==original||typeof e.text!=='string'||!e.text.trim())throw new Error(`Stale stock market text: ${key}`);
    if(e.status==='retained-source-name'?e.text!==original:/[\u3040-\u30ff\u3400-\u9fff]/.test(e.text))throw new Error(`Unreviewed stock market text: ${key}`);
  }
  const source = locales.en;
  for (const [id, locale] of Object.entries(locales)) {
    if (canonicalLocale(id) !== id || !locale.label.trim() || !['ltr','rtl'].includes(locale.direction)) throw new Error(`Invalid locale: ${id}`);
    validateMessages(source.messages, locale.messages, `${id}/app`);
    validateMessages(source.gallery, locale.gallery, `${id}/gallery`);
    validateMessages({ gameTime: source.formats.gameTime }, { gameTime: locale.formats.gameTime }, `${id}/formats`);
    if (locale.formats.weekdays.length !== 7 || locale.formats.weekdays.some(day => !day.trim())) throw new Error(`${id}: seven weekdays required`);
    for (const [form, wording] of Object.entries(locale.formats.frameCount)) {
      if (!['zero','one','two','few','many','other'].includes(form) || !wording.trim() || parameters(wording).join() !== 'count') throw new Error(`${id}: invalid plural form`);
    }
    if (!locale.formats.frameCount.other) throw new Error(`${id}: plural fallback required`);
  }
  const glossary = JSON.parse(await Deno.readTextFile(new URL('../src/locales/glossary.json', import.meta.url)));
  validateGlossary(glossary.terms, locales.en.messages as Record<string, string>, locales.ja.messages as Record<string, string>);
  const review = JSON.parse(await Deno.readTextFile(new URL('../../content/bundled-v2/review.json', import.meta.url)));
  const pluginBundle = bundledPluginLocalization;
  const sourceIndex = JSON.parse(await Deno.readTextFile(new URL('../../content/bundled-v2/source-index.json', import.meta.url)));
  if (pluginBundle.packId !== 'exav-stable-bundled' || pluginBundle.sourceRevision !== review.source.revision || pluginBundle.sourceLocale !== 'ja')
    throw new Error('Plugin localization source changed');
  // Port-original plugins (STRETCH-ROAD-CARS) are bound to the prepared catalog's own file hashes.
  const prepared = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url)));
  const originals = prepared.plugins.filter((plugin: {path:string}) => plugin.path.startsWith('original/'));
  const plugins = [...review.plugins, ...originals];
  if (JSON.stringify(Object.keys(pluginBundle.entries).sort()) !== JSON.stringify(plugins.map((plugin: {id:string}) => plugin.id).sort()))
    throw new Error('Plugin translation coverage changed');
  const japaneseScript = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u;
  for (const plugin of plugins) {
    const entry = pluginBundle.entries[plugin.id];
    const file = plugin.path.startsWith('original/')
      ? { sourceSha256: prepared.original.files.find((file: {path:string}) => file.path === plugin.path)?.sha256 }
      : sourceIndex.files.find((file: {path:string}) => file.path === plugin.path);
    if (entry.sourcePath !== plugin.path || entry.sourceSha256 !== file?.sourceSha256)
      throw new Error(`Stale plugin translation source: ${plugin.id}`);
    for (const field of ['title', 'author'] as const) {
      const value = entry[field];
      if (value.original !== plugin[field] || typeof value.text !== 'string' ||
        (plugin[field].trim() ? !value.text.trim() : value.text !== '') || japaneseScript.test(value.text) ||
        (field === 'author' && !japaneseScript.test(value.original) && value.text !== value.original))
        throw new Error(`Invalid plugin translation: ${plugin.id}/${field}`);
      if (JSON.stringify(parameters(value.text)) !== JSON.stringify(parameters(value.original)))
        throw new Error(`Plugin parameters differ: ${plugin.id}/${field}`);
    }
  }
  if (bundledLocalization.packId !== 'exav-stable-bundled' || bundledLocalization.sourceRevision !== review.source.revision) throw new Error('Content localization source changed');
  for (const [key, entry] of Object.entries(bundledLocalization.entries)) {
    if (key !== `${entry.pluginId}/${entry.contributionId}/${entry.field}`) throw new Error(`Invalid content identity: ${key}`);
    const row = review.translations.find((row: Record<string,string>) => row.path === entry.sourcePath && row.key === entry.sourceKey);
    if (!row || row.sourceSha256 !== entry.sourceSha256 || row.originalText !== entry.originalText ||
      row.originalTextSha256 !== entry.originalTextSha256 || await sha256(new TextEncoder().encode(entry.originalText)) !== entry.originalTextSha256)
      throw new Error(`Stale content translation: ${key}`);
  }
  for (const [id, locale] of Object.entries(bundledLocalization.locales)) {
    if (canonicalLocale(id) !== id) throw new Error(`Invalid content locale: ${id}`);
    for (const [key, entry] of Object.entries(locale.entries)) {
      const original = bundledLocalization.entries[key];
      if (!original || !entry.text.trim() || !['reviewed-with-feature','draft'].includes(entry.status)) throw new Error(`Invalid content translation: ${id}/${key}`);
      if (JSON.stringify(parameters(entry.text)) !== JSON.stringify(parameters(original.originalText))) throw new Error(`Content parameters differ: ${key}`);
    }
  }
  console.log(`Localization checks passed: ${Object.keys(locales).length} UI locales, ${glossary.terms.length} glossary terms, ${Object.keys(bundledLocalization.entries).length} source-bound content strings, ${Object.keys(pluginBundle.entries).length} localized plugins`);
}
if (import.meta.main) await checkLocales();
