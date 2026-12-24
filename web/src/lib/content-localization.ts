import type { RenderCatalog } from './content-recipes.ts';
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

export function contentText(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'|'packIds'>, target: {pluginId:string;id:string},
  field: string, original: string, locale: string): string {
  return localizedPluginField(catalog, target.pluginId, `${target.id}/${field}`, original, locale);
}
