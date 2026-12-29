import type { RenderCatalog } from './content-recipes.ts';
import type { Translations } from './content-profiles.ts';
import { matchLocale } from './locale-matching.ts';

const languages = new WeakMap<object, Map<string, string>>();

/** Use only text embedded in the owning plugin's prepared manifest. */
export function localizedPluginField(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'|'packIds'>, pluginId: string, key: string,
  original: string, locale: string): string {
  const block = catalog.localizations?.[pluginId];
  // A composed catalog carries each optional pack's own blocks (multi-pack design §4).
  if (!block || !(block.packId === catalog.packId || catalog.packIds?.includes(block.packId)) || block.sourceRevision !== catalog.source.revision) return original;
  let matches = languages.get(block);
  if (!matches) languages.set(block, matches = new Map());
  let language = matches.get(locale);
  if (language === undefined) matches.set(locale, language = matchLocale(locale, [block.sourceLocale, ...Object.keys(block.locales)]) ?? '');
  if (!language || language === block.sourceLocale) return original;
  const entry = block.locales[language]?.[key];
  return entry?.source === original && entry.text.trim() ? entry.text : original;
}

/** A field of a prepared profile row (stock, color scheme, …) in the best language its plugin has; English otherwise. */
export function rowText<Field extends string>(row: Record<Field, string> & { translations?: Translations<Field> }, field: Field, locale: string): string {
  const match = matchLocale(locale, ['en', ...Object.keys(row.translations ?? {})]);
  return (match && row.translations?.[match]?.[field]) || row[field];
}

export function contentText(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'|'packIds'>, target: {pluginId:string;id:string},
  field: string, original: string, locale: string): string {
  return localizedPluginField(catalog, target.pluginId, `${target.id}/${field}`, original, locale);
}
